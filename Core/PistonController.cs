using System.Collections.Generic;
using CustomBlocks.Core;
using GameEvent;
using HarmonyLib;
using PistonBlockMod.Blocks;
using UnityEngine;
using UnityEngine.Networking;

namespace PistonBlockMod.Core
{
    public class PistonController : MonoBehaviour, IGameEventListener
    {
        private static readonly AccessTools.FieldRef<Placeable, bool> DisabledFieldRef =
            AccessTools.FieldRefAccess<Placeable, bool>("disabled");

        public float moveDistance = 5f;
        public float moveSpeed = 12f;
        public float cooldown = 0.25f;
        public bool reactToProjectiles = false;

        private PistonBlock customBlock;
        private Placeable realPlaceable;
        private Rigidbody2D rb;

        private Vector3 startPos;
        private Quaternion startRot;
        private Vector3 targetPos;
        private bool isExtended;
        private bool isMoving;
        private bool hasSavedStartPos;
        private bool hasAttachedThisRound;

        private bool paused;
        private bool registeredPauseListener;
        private float pauseStartedAt;
        private float nextAllowedTriggerTime;
        private int activeButtonContacts;
        private bool mustReleaseButton;

        private PhysicsModifier platformMotion;
        private PhysicsModifier[] platformMotionArray;
        private Vector2 lastMotionPosition;
        private Vector2 motionVelocity;
        private bool hasLastMotionPosition;

        private readonly List<BoxCollider2D> triggerColliders = new List<BoxCollider2D>();
        private readonly List<Transform> attachedObjects = new List<Transform>();
        private readonly Dictionary<Transform, Transform> originalParents = new Dictionary<Transform, Transform>();

        private bool IsPlaceableDisabled()
        {
            return realPlaceable != null && DisabledFieldRef(realPlaceable);
        }

        private void Awake()
        {
            customBlock = GetComponent<PistonBlock>();
            realPlaceable = customBlock != null ? customBlock.RealPlaceable : GetComponent<Placeable>();

            rb = GetComponent<Rigidbody2D>();
            if (rb == null)
            {
                rb = gameObject.AddComponent<Rigidbody2D>();
                rb.bodyType = RigidbodyType2D.Kinematic;
                rb.useFullKinematicContacts = false;
            }

            platformMotion = new PhysicsModifier(PhysicsModifier.ModType.BaseMotion, 0f, Vector2.zero, gameObject);
            platformMotionArray = new[] { platformMotion };
        }

        private void Start()
        {
            EnsureButtonTriggers();
        }

        private void OnDestroy()
        {
            if (registeredPauseListener)
                GameEventManager.ChangeListener<PauseEvent>(this, false);
        }

        private void EnsureButtonTriggers()
        {
            PistonButtonSensor[] existing = GetComponentsInChildren<PistonButtonSensor>(true);
            if (existing.Length > 0)
            {
                foreach (PistonButtonSensor sensor in existing)
                {
                    sensor.controller = this;
                    BoxCollider2D existingCollider = sensor.GetComponent<BoxCollider2D>();
                    if (existingCollider != null && !triggerColliders.Contains(existingCollider))
                        triggerColliders.Add(existingCollider);
                }
                return;
            }

            BoxCollider2D mainCollider = GetComponent<BoxCollider2D>();
            Vector2 size = mainCollider != null ? mainCollider.size : Vector2.one;
            Vector2 center = mainCollider != null ? mainCollider.offset : Vector2.zero;
            float halfX = size.x * 0.5f;
            float halfY = size.y * 0.5f;
            const float thickness = 0.25f;

            CreateButtonTrigger("LeftButton", center + new Vector2(-halfX - thickness * 0.35f, 0f), new Vector2(thickness, size.y * 0.8f));
            CreateButtonTrigger("RightButton", center + new Vector2(halfX + thickness * 0.35f, 0f), new Vector2(thickness, size.y * 0.8f));
            CreateButtonTrigger("BottomButton", center + new Vector2(0f, -halfY - thickness * 0.35f), new Vector2(size.x * 0.8f, thickness));
        }

        private void CreateButtonTrigger(string name, Vector2 offset, Vector2 size)
        {
            GameObject button = new GameObject(name);
            button.hideFlags = HideFlags.HideAndDontSave;
            button.layer = gameObject.layer;
            button.transform.SetParent(transform, false);
            button.transform.localPosition = offset;

            BoxCollider2D collider = button.AddComponent<BoxCollider2D>();
            collider.isTrigger = true;
            collider.size = size;
            triggerColliders.Add(collider);

            PistonButtonSensor sensor = button.AddComponent<PistonButtonSensor>();
            sensor.controller = this;
        }

        public void OnBlockPlaced(Placeable placedInstance)
        {
            if (placedInstance != null)
                realPlaceable = placedInstance;

            startPos = transform.position;
            startRot = transform.rotation;
            hasSavedStartPos = true;
            isExtended = false;
            isMoving = false;
            hasAttachedThisRound = false;
            nextAllowedTriggerTime = Time.time;
            activeButtonContacts = 0;
            mustReleaseButton = false;
            ResetMotionTracking();
            FixAttachedHoneySorting();

            if (!registeredPauseListener)
            {
                GameEventManager.ChangeListener<PauseEvent>(this, true);
                registeredPauseListener = true;
            }
        }

        private void FixAttachedHoneySorting()
        {
            foreach (HoneyPiece honey in GetComponentsInChildren<HoneyPiece>(true))
            {
                foreach (SpriteRenderer renderer in honey.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    renderer.sortingLayerName = "MovingBlocks";
                    renderer.sortingOrder = 5;
                }
            }
        }

        private bool IsPlayPhase()
        {
            GameControl game = LobbyManager.instance?.CurrentGameController;
            if (game == null)
                return true;
            return game.Phase == GameControl.GamePhase.PLAY || game.Phase == GameControl.GamePhase.SUDDENDEATH;
        }

        private bool CanAcceptTrigger()
        {
            return !paused && !isMoving && Time.time >= nextAllowedTriggerTime;
        }

        public void OnButtonContactEntered()
        {
            activeButtonContacts++;
            if (mustReleaseButton)
                return;

            if (!CanAcceptTrigger())
            {
                // A contact made while moving or cooling down is discarded.
                // The sensor must be fully released before it can arm again.
                mustReleaseButton = true;
                return;
            }

            mustReleaseButton = true;
            ActivateFromButton();
        }

        public void OnButtonContactExited()
        {
            activeButtonContacts = Mathf.Max(0, activeButtonContacts - 1);
            if (activeButtonContacts == 0)
                mustReleaseButton = false;
        }

        // Kept as a direct entry point for integrations that invoke a press
        // without going through a trigger collider.
        public void OnButtonPressed()
        {
            if (!CanAcceptTrigger())
                return;
            ActivateFromButton();
        }

        private void ActivateFromButton()
        {
            if (realPlaceable == null || !realPlaceable.Placed || IsPlaceableDisabled())
                return;
            if (realPlaceable.PickedUp || realPlaceable.Placing || !IsPlayPhase() || !CanAcceptTrigger())
                return;

            if (NetworkServer.active && customBlock != null)
            {
                // CustomBlockNet relays this event back to the host as well as
                // other peers. The host must not toggle locally a second time.
                CustomBlockNet.Send(PistonBlock.NetActionToggle, realPlaceable.ID, realPlaceable.ID, Vector3.zero);
            }
            else
            {
                ExecuteToggle();
            }
        }

        public void ExecuteToggle()
        {
            if (realPlaceable == null || !realPlaceable.Placed || IsPlaceableDisabled())
                return;
            if (realPlaceable.PickedUp || realPlaceable.Placing || !IsPlayPhase() || !CanAcceptTrigger())
                return;

            if (!hasSavedStartPos)
            {
                startPos = transform.position;
                startRot = transform.rotation;
                hasSavedStartPos = true;
            }

            if (!hasAttachedThisRound)
            {
                AttachHoneyAndGluedBlocks();
                hasAttachedThisRound = true;
            }

            isExtended = !isExtended;
            targetPos = isExtended ? startPos + transform.up * moveDistance : startPos;
            isMoving = true;
        }

        private void FixedUpdate()
        {
            bool inPlay = IsPlayPhase();
            for (int i = 0; i < triggerColliders.Count; i++)
            {
                // Keep sensors alive during a pause so an occupied button can
                // still track its eventual release; controller logic ignores
                // new presses while paused.
                if (triggerColliders[i] != null)
                    triggerColliders[i].enabled = inPlay;
            }

            if (paused)
            {
                motionVelocity = Vector2.zero;
                GetPlatformMotionModifier();
                ResetMotionTracking();
                return;
            }

            UpdateMotionTracking();

            if (realPlaceable == null || !realPlaceable.Placed || realPlaceable.PickedUp || realPlaceable.Placing)
            {
                motionVelocity = Vector2.zero;
                GetPlatformMotionModifier();
                ResetMotionTracking();
                return;
            }

            if (!inPlay)
            {
                if (isMoving || isExtended || hasAttachedThisRound)
                {
                    isMoving = false;
                    isExtended = false;
                    transform.position = startPos;
                    transform.rotation = startRot;
                    if (rb != null)
                        rb.position = startPos;
                    DetachAllObjects();
                    hasAttachedThisRound = false;
                    nextAllowedTriggerTime = Time.time;
                    ResetMotionTracking();
                }
                FixAttachedHoneySorting();
                return;
            }

            if (!isMoving)
                return;

            if (IsPlaceableDisabled())
            {
                DetachAllObjects();
                hasAttachedThisRound = false;
                isMoving = false;
                motionVelocity = Vector2.zero;
                GetPlatformMotionModifier();
                nextAllowedTriggerTime = Time.time;
                return;
            }

            Vector3 nextPosition = Vector3.MoveTowards(transform.position, targetPos, moveSpeed * Time.fixedDeltaTime);
            if (rb != null)
                rb.MovePosition(nextPosition);
            else
                transform.position = nextPosition;

            if (Vector3.Distance(nextPosition, targetPos) < 0.005f)
            {
                transform.position = targetPos;
                if (rb != null)
                    rb.position = targetPos;
                isMoving = false;
                nextAllowedTriggerTime = Time.time + Mathf.Max(0f, cooldown);
            }
        }

        private void AttachHoneyAndGluedBlocks()
        {
            DetachAllObjects();

            Queue<HoneyPiece> honeyToCheck = new Queue<HoneyPiece>();
            HashSet<HoneyPiece> checkedHoney = new HashSet<HoneyPiece>();
            HashSet<Placeable> attachedPlaceables = new HashSet<Placeable>();
            EnqueueHoneyPieces(transform, honeyToCheck, checkedHoney);

            while (honeyToCheck.Count > 0)
            {
                HoneyPiece honey = honeyToCheck.Dequeue();
                if (honey == null)
                    continue;

                foreach (Placeable piece in honey.GetPiecesAtAttachPoints())
                {
                    if (piece == null || piece == realPlaceable)
                        continue;

                    Placeable blockToAttach = piece;
                    MultipiecePart part = piece as MultipiecePart;
                    if (part != null && part.MainBlock != null)
                        blockToAttach = part.MainBlock;

                    if (blockToAttach == null || blockToAttach == realPlaceable)
                        continue;
                    Transform root = blockToAttach.transform;
                    if (root == transform || root.IsChildOf(transform) || !attachedPlaceables.Add(blockToAttach))
                        continue;

                    attachedObjects.Add(root);
                    originalParents[root] = root.parent;
                    root.SetParent(transform, true);
                    EnqueueHoneyPieces(root, honeyToCheck, checkedHoney);
                }
            }
        }

        private static void EnqueueHoneyPieces(Transform root, Queue<HoneyPiece> queue, HashSet<HoneyPiece> visited)
        {
            if (root == null)
                return;
            foreach (HoneyPiece honey in root.GetComponentsInChildren<HoneyPiece>(true))
            {
                if (honey != null && visited.Add(honey))
                    queue.Enqueue(honey);
            }
        }

        private void DetachAllObjects()
        {
            for (int i = attachedObjects.Count - 1; i >= 0; i--)
            {
                Transform item = attachedObjects[i];
                if (item != null && originalParents.TryGetValue(item, out Transform originalParent))
                    item.SetParent(originalParent, true);
            }
            attachedObjects.Clear();
            originalParents.Clear();
        }

        public PhysicsModifier GetPlatformMotionModifier()
        {
            if (platformMotion == null)
                return null;

            if (motionVelocity.sqrMagnitude > 0.000001f)
            {
                platformMotion.Direction = motionVelocity.normalized;
                platformMotion.Magnitude = motionVelocity.magnitude;
            }
            else
            {
                platformMotion.Direction = Vector2.zero;
                platformMotion.Magnitude = 0f;
            }
            return platformMotion;
        }

        public PhysicsModifier[] GetPlatformMotionModifiers()
        {
            GetPlatformMotionModifier();
            return platformMotionArray;
        }

        private void ResetMotionTracking()
        {
            lastMotionPosition = rb != null ? rb.position : (Vector2)transform.position;
            hasLastMotionPosition = true;
            motionVelocity = Vector2.zero;
            GetPlatformMotionModifier();
        }

        private void UpdateMotionTracking()
        {
            Vector2 current = rb != null ? rb.position : (Vector2)transform.position;
            if (!hasLastMotionPosition || Time.fixedDeltaTime <= 0f)
            {
                lastMotionPosition = current;
                hasLastMotionPosition = true;
                motionVelocity = Vector2.zero;
            }
            else
            {
                motionVelocity = (current - lastMotionPosition) / Time.fixedDeltaTime;
                lastMotionPosition = current;
            }
            GetPlatformMotionModifier();
        }

        public void handleEvent(global::GameEvent.GameEvent e)
        {
            PauseEvent pauseEvent = e as PauseEvent;
            if (pauseEvent == null)
                return;

            if (pauseEvent.Paused && !paused)
            {
                paused = true;
                pauseStartedAt = Time.time;
                if (activeButtonContacts > 0)
                    mustReleaseButton = true;
                motionVelocity = Vector2.zero;
                GetPlatformMotionModifier();
            }
            else if (!pauseEvent.Paused && paused)
            {
                paused = false;
                nextAllowedTriggerTime += Time.time - pauseStartedAt;
                ResetMotionTracking();
            }
        }

        private void OnDisable()
        {
            DetachAllObjects();
            hasAttachedThisRound = false;
            isMoving = false;
            motionVelocity = Vector2.zero;
            GetPlatformMotionModifier();
            ResetMotionTracking();
        }
    }
}
