using System.Collections.Generic;
using CustomBlocks.Core;
using HarmonyLib;
using PistonBlockMod.Blocks;
using UnityEngine;
using UnityEngine.Networking;

namespace PistonBlockMod.Core
{
    public class PistonController : MonoBehaviour
    {
        private static readonly AccessTools.FieldRef<Placeable, bool> DisabledFieldRef =
            AccessTools.FieldRefAccess<Placeable, bool>("disabled");

        public float moveDistance = 5f;
        public float moveSpeed = 12f;
        public float cooldown = 0.4f;

        // Если true — реагирует также на стрелы арбалета, шайбы и падающие физ. объекты
        public bool reactToProjectiles = false;

        private PistonBlock customBlock;
        private Placeable realPlaceable;
        private Rigidbody2D rb;

        private Vector3 startPos;
        private Quaternion startRot;
        private Vector3 targetPos;

        private bool isExtended = false;
        private bool isMoving = false;
        private bool hasSavedStartPos = false;
        private bool hasAttachedThisRound = false;
        private float lastTriggerTime = -10f;

        // UCH's CharacterRaycaster reads BaseMotion from the Placeable under
        // the player's feet. A Harmony postfix exposes this modifier for the
        // vanilla Placeable component that shares this GameObject.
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

            platformMotion = new PhysicsModifier(
                PhysicsModifier.ModType.BaseMotion,
                0f,
                Vector2.zero,
                gameObject
            );
            platformMotionArray = new[] { platformMotion };
            ResetMotionTracking();
        }

        private void Start()
        {
            if (realPlaceable == null)
            {
                realPlaceable = customBlock != null ? customBlock.RealPlaceable : GetComponent<Placeable>();
            }

            BoxCollider2D mainCol = null;
            foreach (var col in GetComponentsInChildren<BoxCollider2D>(true))
            {
                if (!col.isTrigger)
                {
                    mainCol = col;
                    break;
                }
            }

            Vector2 size = mainCol != null ? mainCol.size : Vector2.one;
            Vector2 center = mainCol != null
                ? (Vector2)transform.InverseTransformPoint(mainCol.transform.TransformPoint(mainCol.offset))
                : Vector2.zero;

            float halfX = size.x * 0.5f;
            float halfY = size.y * 0.5f;
            float thickness = 0.25f;

            CreateButtonTrigger("LeftButton", center + new Vector2(-halfX - thickness * 0.35f, 0f), new Vector2(thickness, size.y * 0.8f));
            CreateButtonTrigger("RightButton", center + new Vector2(halfX + thickness * 0.35f, 0f), new Vector2(thickness, size.y * 0.8f));
            CreateButtonTrigger("BottomButton", center + new Vector2(0f, -halfY - thickness * 0.35f), new Vector2(size.x * 0.8f, thickness));
        }

        private void CreateButtonTrigger(string name, Vector2 offset, Vector2 size)
        {
            GameObject btnObj = new GameObject(name);
            btnObj.layer = 0;

            btnObj.transform.SetParent(transform);
            btnObj.transform.localPosition = offset;
            btnObj.transform.localRotation = Quaternion.identity;

            BoxCollider2D col = btnObj.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = size;
            triggerColliders.Add(col);

            PistonButtonSensor sensor = btnObj.AddComponent<PistonButtonSensor>();
            sensor.controller = this;
        }

        public void OnBlockPlaced(Placeable placedInstance)
        {
            if (placedInstance != null)
            {
                realPlaceable = placedInstance;
            }

            startPos = transform.position;
            startRot = transform.rotation;
            hasSavedStartPos = true;
            isExtended = false;
            isMoving = false;
            hasAttachedThisRound = false;
            ResetMotionTracking();

            FixAttachedHoneySorting();
        }

        private void FixAttachedHoneySorting()
        {
            foreach (var honey in GetComponentsInChildren<HoneyPiece>(true))
            {
                foreach (var sr in honey.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    sr.sortingLayerName = "MovingBlocks";
                    sr.sortingOrder = 5;
                }
            }
        }

        private bool IsPlayPhase()
        {
            GameControl gc = LobbyManager.instance?.CurrentGameController;
            if (gc == null) return true;
            return gc.Phase == GameControl.GamePhase.PLAY || gc.Phase == GameControl.GamePhase.SUDDENDEATH;
        }

        public void OnButtonPressed()
        {
            if (realPlaceable == null || !realPlaceable.Placed || IsPlaceableDisabled())
                return;

            if (realPlaceable.PickedUp || realPlaceable.Placing || !IsPlayPhase())
                return;

            if (isMoving || Time.time - lastTriggerTime < cooldown)
                return;

            if (NetworkServer.active && customBlock != null)
            {
                CustomBlockNet.Send(PistonBlock.NetActionToggle, realPlaceable.ID, realPlaceable.ID, Vector3.zero);
                if (!isMoving)
                {
                    ExecuteToggle();
                }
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

            if (isMoving) return;

            lastTriggerTime = Time.time;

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
            targetPos = isExtended
                ? startPos + (transform.up * moveDistance)
                : startPos;

            isMoving = true;
        }

        private void FixedUpdate()
        {
            // Match the vanilla MovingPlatform approach: publish the actual
            // displacement from the previous physics step, not the requested
            // target displacement. CharacterRaycaster consumes this value.
            UpdateMotionTracking();

            bool inPlay = IsPlayPhase();
            for (int i = 0; i < triggerColliders.Count; i++)
            {
                if (triggerColliders[i] != null && triggerColliders[i].enabled != inPlay)
                    triggerColliders[i].enabled = inPlay;
            }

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

                    if (hasSavedStartPos)
                    {
                        transform.position = startPos;
                        transform.rotation = startRot;
                        if (rb != null) rb.position = startPos;
                    }

                    ResetMotionTracking();
                    DetachAllObjects();
                    hasAttachedThisRound = false;
                }
                FixAttachedHoneySorting();
                return;
            }

            if (!isMoving) return;

            if (IsPlaceableDisabled())
            {
                DetachAllObjects();
                hasAttachedThisRound = false;
                isMoving = false;
                motionVelocity = Vector2.zero;
                GetPlatformMotionModifier();
                return;
            }

            Vector3 nextPos = Vector3.MoveTowards(transform.position, targetPos, moveSpeed * Time.fixedDeltaTime);

            if (rb != null)
                rb.MovePosition(nextPos);
            else
                transform.position = nextPos;

            if (Vector3.Distance(transform.position, targetPos) < 0.005f)
            {
                transform.position = targetPos;
                if (rb != null) rb.position = targetPos;
                isMoving = false;
            }
        }

        /// <summary>
        /// Returns the same kind of BaseMotion modifier used by UCH's vanilla
        /// MovingPlatform. The game copies this modifier into the character's
        /// physics state each fixed step, so the player can still jump or walk
        /// off the piston normally.
        /// </summary>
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
            Vector2 currentPosition = rb != null ? rb.position : (Vector2)transform.position;

            if (!hasLastMotionPosition || Time.fixedDeltaTime <= 0f)
            {
                lastMotionPosition = currentPosition;
                hasLastMotionPosition = true;
                motionVelocity = Vector2.zero;
            }
            else
            {
                motionVelocity = (currentPosition - lastMotionPosition) / Time.fixedDeltaTime;
                lastMotionPosition = currentPosition;
            }

            GetPlatformMotionModifier();
        }

        private void AttachHoneyAndGluedBlocks()
        {
            DetachAllObjects();
            if (realPlaceable == null)
                return;

            // Walk the actual reverse-attachment points on each HoneyPiece.
            // The previous OverlapBox approach treated the mere presence of
            // honey anywhere in a combined bounds as permission to attach every
            // nearby Placeable, which made all sides of the piston act sticky.
            Queue<HoneyPiece> honeyToCheck = new Queue<HoneyPiece>();
            HashSet<HoneyPiece> checkedHoney = new HashSet<HoneyPiece>();
            HashSet<Placeable> attachedPlaceables = new HashSet<Placeable>();

            EnqueueHoneyPieces(realPlaceable.transform, honeyToCheck, checkedHoney);

            while (honeyToCheck.Count > 0)
            {
                HoneyPiece honey = honeyToCheck.Dequeue();
                if (honey == null)
                    continue;

                Placeable honeyParent = honey.ParentPiece;
                Placeable[] piecesAtAttachPoints = honey.GetPiecesAtAttachPoints();

                foreach (Placeable piece in piecesAtAttachPoints)
                {
                    if (piece == null || piece == honeyParent || piece == realPlaceable)
                        continue;

                    // A honey segment is part of a MultipieceBlock. Move the
                    // complete block rather than detaching one of its parts.
                    Placeable blockToAttach = piece;
                    MultipiecePart multipiecePart = piece as MultipiecePart;
                    if (multipiecePart != null && multipiecePart.MainBlock != null)
                        blockToAttach = multipiecePart.MainBlock;

                    if (blockToAttach == null || blockToAttach == realPlaceable)
                        continue;
                    if (blockToAttach.transform == transform || blockToAttach.transform.IsChildOf(transform))
                        continue;
                    if (!attachedPlaceables.Add(blockToAttach))
                        continue;

                    Transform root = blockToAttach.transform;
                    attachedObjects.Add(root);
                    originalParents[root] = root.parent;
                    root.SetParent(transform, true);

                    // Continue through glue attached to the newly discovered
                    // block, preserving multi-block chains without broad-phase
                    // overlap searches.
                    EnqueueHoneyPieces(root, honeyToCheck, checkedHoney);
                }
            }
        }

        private static void EnqueueHoneyPieces(
            Transform root,
            Queue<HoneyPiece> queue,
            HashSet<HoneyPiece> visited)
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
                Transform obj = attachedObjects[i];
                if (obj != null && originalParents.TryGetValue(obj, out Transform origParent))
                {
                    obj.SetParent(origParent, true);
                }
            }
            attachedObjects.Clear();
            originalParents.Clear();
        }

        private void OnDisable()
        {
            DetachAllObjects();
            hasAttachedThisRound = false;
            isMoving = false;
            motionVelocity = Vector2.zero;
            ResetMotionTracking();
        }
    }
}