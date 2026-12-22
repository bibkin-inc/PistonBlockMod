using System.Collections.Generic;
using CustomBlocks.Core;
using GameEvent;
using PistonBlockMod.Blocks;
using UnityEngine;
using UnityEngine.Networking;

namespace PistonBlockMod.Core
{
    /// <summary>
    /// Controls a fixed base and a non-Placeable moving head GameObject.
    /// The base is the only game block/Placeable. Blocks caught by the head are
    /// registered as children of the base, then moved by the head's displacement.
    /// </summary>
    public class ClassicPistonController : MonoBehaviour, IGameEventListener
    {
        public float moveDistance = 1f;
        public float moveSpeed = 6f;
        public float cooldown = 0.25f;
        public bool reactToProjectiles = true;

        private sealed class MovingPieceLink
        {
            public Placeable Piece;
            public Transform OriginalParent;
            public Vector3 HeadLocalPosition;
            public Quaternion HeadLocalRotation;
            public bool Permanent;
        }

        private ClassicPistonBlock customBlock;
        private Placeable basePlaceable;
        private Transform headTransform;
        private Rigidbody2D headBody;
        private BoxCollider2D headCollider;
        private BoxCollider2D baseCollider;
        private BoxCollider2D shaftCollider;
        private SpriteRenderer rodRenderer;

        // Head positions are relative to the base. The whole assembly can be
        // pushed by another piston while this head is extending/retracting.
        private Vector3 retractedHeadLocalPosition;
        private Vector3 targetHeadLocalPosition;

        // Actual world velocity includes both head extension and movement of
        // the base to which the head is parented.
        private Vector2 lastHeadWorldPosition;
        private Vector2 headVelocity;
        private bool hasLastHeadWorldPosition;
        private bool shaftCollisionFilterReady;

        private bool isExtended;
        private bool isMoving;
        private bool stickyFaceCovered;
        private bool paused;
        private bool registeredPauseListener;
        private float pauseStartedAt;
        private float nextAllowedTriggerTime;
        private int activeButtonContacts;
        private bool mustReleaseButton;

        private readonly List<BoxCollider2D> buttonColliders = new List<BoxCollider2D>();
        private readonly List<MovingPieceLink> movingPieces = new List<MovingPieceLink>();

        private PhysicsModifier platformMotion;
        private PhysicsModifier[] platformMotionArray;

        private void Awake()
        {
            customBlock = GetComponent<ClassicPistonBlock>();
            basePlaceable = customBlock != null ? customBlock.RealPlaceable : GetComponent<Placeable>();
            baseCollider = GetComponent<BoxCollider2D>();

            headTransform = transform.Find("ClassicPistonHead");
            if (headTransform != null)
            {
                headBody = headTransform.GetComponent<Rigidbody2D>();
                headCollider = headTransform.GetComponent<BoxCollider2D>();
                if (headBody != null)
                {
                    headBody.bodyType = RigidbodyType2D.Kinematic;
                    headBody.gravityScale = 0f;
                    headBody.freezeRotation = true;
                    headBody.useFullKinematicContacts = true;
                    headBody.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
                    headBody.interpolation = RigidbodyInterpolation2D.Interpolate;
                }

                platformMotion = new PhysicsModifier(
                    PhysicsModifier.ModType.BaseMotion,
                    0f,
                    Vector2.zero,
                    headTransform.gameObject
                );
                platformMotionArray = new[] { platformMotion };
                IgnoreInternalHeadCollisions();
            }

            rodRenderer = transform.Find("ClassicPistonRod")?.GetComponent<SpriteRenderer>();
            EnsureShaftCollider();
            EnsureButtonSensors();
            UpdateRod();
        }

        private void IgnoreInternalHeadCollisions()
        {
            if (headCollider == null || basePlaceable == null)
                return;

            Collider2D[] allColliders = basePlaceable.GetComponentsInChildren<Collider2D>(true);
            foreach (Collider2D ownCollider in allColliders)
            {
                if (ownCollider == null || ownCollider == headCollider)
                    continue;
                if (ownCollider.transform == headTransform || ownCollider.transform.IsChildOf(headTransform))
                    continue;

                Physics2D.IgnoreCollision(headCollider, ownCollider, true);
            }
        }

        private void Start()
        {
            if (headBody != null && headTransform != null)
            {
                headBody.position = headTransform.position;
                retractedHeadLocalPosition = headTransform.localPosition;
                targetHeadLocalPosition = retractedHeadLocalPosition;
                ResetHeadMotionTracking();
            }
            UpdateRod();
        }

        private void OnDestroy()
        {
            if (registeredPauseListener)
                GameEventManager.ChangeListener<PauseEvent>(this, false);
            DetachAllMovingPieces();
            headVelocity = Vector2.zero;
            GetPlatformMotionModifier();
        }

        private void EnsureShaftCollider()
        {
            if (shaftCollider != null)
                return;

            GameObject blocker = new GameObject("ClassicPistonShaftCollider");
            blocker.hideFlags = HideFlags.HideAndDontSave;
            blocker.layer = gameObject.layer;
            blocker.transform.SetParent(transform, false);
            blocker.transform.localPosition = Vector3.zero;
            blocker.transform.localRotation = Quaternion.identity;

            shaftCollider = blocker.AddComponent<BoxCollider2D>();
            shaftCollider.isTrigger = false;
            shaftCollider.size = new Vector2(0.9f, 0.05f);
            shaftCollider.enabled = false;
        }

        private void UpdateShaftCollider()
        {
            if (shaftCollider == null || headTransform == null || headCollider == null)
                return;

            shaftCollider.gameObject.layer = gameObject.layer;

            float baseFront = baseCollider != null
                ? baseCollider.offset.y + baseCollider.size.y * 0.5f
                : 0.5f;
            float headBack = headTransform.localPosition.y
                + headCollider.offset.y - headCollider.size.y * 0.5f;
            float gapLength = headBack - baseFront;

            bool placedInPlay = basePlaceable != null
                && basePlaceable.Placed
                && !basePlaceable.PickedUp
                && !basePlaceable.Placing
                && IsPlayPhase();

            if (!placedInPlay || gapLength <= 0.025f)
            {
                shaftCollider.enabled = false;
                shaftCollisionFilterReady = false;
                return;
            }

            // The art rod is deliberately narrow. This invisible, broad
            // collision bridge closes the otherwise walkable slot between the
            // base and head when the piston is extended. Placeable collisions
            // are ignored separately so it acts as a player/world barrier
            // without becoming an extra block in the honey/pushing assembly.
            float baseWidth = baseCollider != null ? baseCollider.size.x : 1f;
            float headWidth = headCollider.size.x;
            float bridgeWidth = Mathf.Min(baseWidth * 0.96f, Mathf.Max(headWidth, baseWidth * 0.9f));
            shaftCollider.size = new Vector2(bridgeWidth, gapLength + 0.06f);
            shaftCollider.offset = Vector2.zero;
            shaftCollider.transform.localPosition = new Vector3(0f, (baseFront + headBack) * 0.5f, 0f);
            shaftCollider.enabled = true;
        }

        private void RefreshShaftCollisionIgnores()
        {
            if (shaftCollider == null)
                return;

            Collider2D[] colliders = UnityEngine.Object.FindObjectsOfType<Collider2D>();
            foreach (Collider2D other in colliders)
            {
                if (other == null || other == shaftCollider)
                    continue;

                Placeable owner = other.GetComponentInParent<Placeable>();
                if (owner != null || other.transform.IsChildOf(transform))
                    Physics2D.IgnoreCollision(shaftCollider, other, true);
            }

            if (headCollider != null)
                Physics2D.IgnoreCollision(shaftCollider, headCollider, true);
        }

        private void EnsureButtonSensors()
        {
            ClassicPistonButtonSensor[] existing = GetComponentsInChildren<ClassicPistonButtonSensor>(true);
            if (existing.Length > 0)
            {
                foreach (ClassicPistonButtonSensor sensor in existing)
                {
                    sensor.controller = this;
                    BoxCollider2D existingCollider = sensor.GetComponent<BoxCollider2D>();
                    if (existingCollider != null && !buttonColliders.Contains(existingCollider))
                        buttonColliders.Add(existingCollider);
                }
                return;
            }

            BoxCollider2D mainCollider = GetComponent<BoxCollider2D>();
            Vector2 size = mainCollider != null ? mainCollider.size : Vector2.one;
            Vector2 center = mainCollider != null ? mainCollider.offset : Vector2.zero;
            float halfX = size.x * 0.5f;
            float halfY = size.y * 0.5f;
            const float thickness = 0.25f;

            CreateButton("LeftButton", center + new Vector2(-halfX - thickness * 0.35f, 0f), new Vector2(thickness, size.y * 0.8f));
            CreateButton("RightButton", center + new Vector2(halfX + thickness * 0.35f, 0f), new Vector2(thickness, size.y * 0.8f));
            CreateButton("BottomButton", center + new Vector2(0f, -halfY - thickness * 0.35f), new Vector2(size.x * 0.8f, thickness));
        }

        private void CreateButton(string name, Vector2 localPosition, Vector2 size)
        {
            GameObject button = new GameObject(name);
            button.hideFlags = HideFlags.HideAndDontSave;
            button.layer = gameObject.layer;
            button.transform.SetParent(transform, false);
            button.transform.localPosition = localPosition;

            BoxCollider2D collider = button.AddComponent<BoxCollider2D>();
            collider.isTrigger = true;
            collider.size = size;
            buttonColliders.Add(collider);

            ClassicPistonButtonSensor sensor = button.AddComponent<ClassicPistonButtonSensor>();
            sensor.controller = this;
        }

        public void OnBlockPlaced(Placeable placedInstance)
        {
            if (placedInstance != null)
                basePlaceable = placedInstance;

            if (headTransform == null || headBody == null)
                return;

            if (headCollider != null)
                headCollider.enabled = true;
            IgnoreInternalHeadCollisions();

            // No second Placeable is attached here. The head is a normal child
            // GameObject with its own kinematic body and collider only.
            headTransform.localPosition = Vector3.up * 0.34f;
            headBody.position = headTransform.position;
            retractedHeadLocalPosition = headTransform.localPosition;
            targetHeadLocalPosition = retractedHeadLocalPosition;
            isExtended = false;
            isMoving = false;
            stickyFaceCovered = false;
            nextAllowedTriggerTime = Time.time;
            activeButtonContacts = 0;
            mustReleaseButton = false;
            MoveAttachedPiecesToHead();
            DetachTemporaryPieces();
            shaftCollisionFilterReady = false;
            ResetHeadMotionTracking();
            UpdateRod();

            if (!registeredPauseListener)
            {
                GameEventManager.ChangeListener<PauseEvent>(this, true);
                registeredPauseListener = true;
            }
        }

        public void OnButtonContactEntered()
        {
            activeButtonContacts++;
            if (mustReleaseButton)
                return;

            if (!CanAcceptTrigger())
            {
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

        public void OnButtonPressed()
        {
            if (CanAcceptTrigger())
                ActivateFromButton();
        }

        private void ActivateFromButton()
        {
            if (paused || basePlaceable == null || !basePlaceable.Placed || basePlaceable.PickedUp || basePlaceable.Placing)
                return;
            if (!IsPlayPhase() || !CanAcceptTrigger())
                return;

            if (NetworkServer.active && customBlock != null)
            {
                CustomBlockNet.Send(PistonBlock.NetActionToggle, basePlaceable.ID, basePlaceable.ID, Vector3.zero);
            }
            else
            {
                ExecuteToggle();
            }
        }

        public void ExecuteToggle()
        {
            if (paused || basePlaceable == null || !basePlaceable.Placed || basePlaceable.PickedUp || basePlaceable.Placing)
                return;
            if (!IsPlayPhase() || !CanAcceptTrigger() || headTransform == null || headBody == null)
                return;

            if (!isExtended)
            {
                // A normal 1x1 block already touching the retracted head becomes
                // a permanent cap. It moves with the head and pushes, but does
                // not pull the next block when the head retracts.
                stickyFaceCovered = TryAttachFrontBlock(permanentCover: true);
                isExtended = true;
                targetHeadLocalPosition = retractedHeadLocalPosition + Vector3.up * moveDistance;
            }
            else
            {
                if (!stickyFaceCovered)
                    stickyFaceCovered = TryAttachFrontBlock(permanentCover: false);

                isExtended = false;
                targetHeadLocalPosition = retractedHeadLocalPosition;
            }

            isMoving = true;
        }

        private bool CanAcceptTrigger()
        {
            return !paused && !isMoving && Time.time >= nextAllowedTriggerTime;
        }

        private bool IsPlayPhase()
        {
            GameControl game = LobbyManager.instance?.CurrentGameController;
            return game == null || game.Phase == GameControl.GamePhase.PLAY || game.Phase == GameControl.GamePhase.SUDDENDEATH;
        }

        private void FixedUpdate()
        {
            if (headBody == null || headTransform == null)
                return;

            bool inPlay = IsPlayPhase();
            bool blockIsPlaced = basePlaceable != null
                && basePlaceable.Placed
                && !basePlaceable.PickedUp
                && !basePlaceable.Placing;

            if (headCollider != null && headCollider.enabled != blockIsPlaced)
            {
                headCollider.enabled = blockIsPlaced;
                if (blockIsPlaced)
                    IgnoreInternalHeadCollisions();
            }

            if (!inPlay || !blockIsPlaced)
                shaftCollisionFilterReady = false;

            for (int i = 0; i < buttonColliders.Count; i++)
            {
                if (buttonColliders[i] != null)
                    buttonColliders[i].enabled = inPlay && !paused;
            }

            if (paused)
            {
                ResetHeadMotionTracking();
                return;
            }

            if (!blockIsPlaced || !inPlay)
            {
                ResetHeadToRetracted();
                return;
            }

            // The parent Placeable may have been moved by another piston since
            // the previous physics step. Re-sync the child body to that current
            // parent position before applying this head's own local movement.
            headBody.position = headTransform.position;

            if (isMoving)
            {
                Vector3 currentLocalPosition = headTransform.localPosition;
                Vector3 nextLocalPosition = Vector3.MoveTowards(
                    currentLocalPosition,
                    targetHeadLocalPosition,
                    moveSpeed * Time.fixedDeltaTime
                );

                Vector2 currentWorldPosition = headTransform.position;
                Vector2 nextWorldPosition = transform.TransformPoint(nextLocalPosition);
                Vector2 headExtensionDelta = nextWorldPosition - currentWorldPosition;

                if (headExtensionDelta.sqrMagnitude > 0.000001f)
                {
                    // Push only by the head's own extension delta. Movement
                    // inherited from the base has already moved the whole
                    // child hierarchy and must not push the row a second time.
                    if (isExtended)
                        PushBlocksAhead(headExtensionDelta);

                    headBody.MovePosition(nextWorldPosition);
                    headTransform.localPosition = nextLocalPosition;
                    MoveAttachedPiecesToHead();
                    Physics2D.SyncTransforms();
                }

                if (Vector3.Distance(nextLocalPosition, targetHeadLocalPosition) <= 0.005f)
                {
                    headTransform.localPosition = targetHeadLocalPosition;
                    headBody.position = headTransform.position;
                    MoveAttachedPiecesToHead();
                    Physics2D.SyncTransforms();
                    isMoving = false;
                    nextAllowedTriggerTime = Time.time + Mathf.Max(0f, cooldown);

                    if (isExtended && !stickyFaceCovered)
                        stickyFaceCovered = TryAttachFrontBlock(permanentCover: false);
                    else if (!isExtended)
                    {
                        DetachTemporaryPieces();
                        stickyFaceCovered = permanentCoverExists;
                    }
                }
            }

            UpdateHeadMotionTracking();
            UpdateRod();
            if (blockIsPlaced && inPlay && shaftCollider != null
                && shaftCollider.enabled && !shaftCollisionFilterReady)
            {
                // Ignore placed-block colliders only after the bridge collider
                // is active; Unity may clear IgnoreCollision state on disable.
                RefreshShaftCollisionIgnores();
                shaftCollisionFilterReady = true;
            }
        }

        private bool TryAttachFrontBlock(bool permanentCover)
        {
            if (headTransform == null || headCollider == null || basePlaceable == null)
                return false;
            if (permanentCoverExists || HasTemporaryAttachment())
                return true;

            Vector2 direction = transform.up;
            float angle = transform.eulerAngles.z;
            Vector2 center = (Vector2)headTransform.position + direction * 0.22f;
            Vector2 size = new Vector2(0.82f, 0.22f);
            Collider2D[] hits = Physics2D.OverlapBoxAll(center, size, angle);

            Placeable best = null;
            float bestDistance = float.MaxValue;

            foreach (Collider2D hit in hits)
            {
                if (hit == null)
                    continue;

                Placeable candidate = hit.GetComponentInParent<Placeable>();
                if (candidate == null || candidate == basePlaceable)
                    continue;

                MultipiecePart part = candidate as MultipiecePart;
                if (part != null && part.MainBlock != null)
                    candidate = part.MainBlock;

                if (candidate == null || candidate == basePlaceable)
                    continue;
                if (candidate.transform == transform || candidate.transform.IsChildOf(transform))
                    continue;
                if (!candidate.Placed || candidate.PickedUp || candidate.MarkedForDestruction || candidate.isSetPiece)
                    continue;
                if (candidate.ParentPiece != null && candidate.ParentPiece != basePlaceable)
                    continue;
                if (IsAlreadyAttached(candidate))
                    continue;

                Vector2 delta = (Vector2)candidate.transform.position - (Vector2)headTransform.position;
                float distance = Vector2.Dot(delta, direction);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = candidate;
                }
            }

            if (best == null)
                return false;

            return AttachPieceToHead(best, permanentCover);
        }

        private bool AttachPieceToHead(Placeable piece, bool permanent)
        {
            if (piece == null || basePlaceable == null || IsAlreadyAttached(piece))
                return piece != null && IsAlreadyAttached(piece);

            Transform originalParent = piece.transform.parent;
            Vector3 headLocalPosition = headTransform.InverseTransformPoint(piece.transform.position);
            Quaternion headLocalRotation = Quaternion.Inverse(headTransform.rotation) * piece.transform.rotation;

            // Keep the real Placeable child relationship on the single base
            // Placeable so QuickSaver/networking continue to see a valid block.
            // The controller then keeps this child at a stable offset from head.
            basePlaceable.AttachPiece(piece);
            movingPieces.Add(new MovingPieceLink
            {
                Piece = piece,
                OriginalParent = originalParent,
                HeadLocalPosition = headLocalPosition,
                HeadLocalRotation = headLocalRotation,
                Permanent = permanent
            });
            return true;
        }

        private bool permanentCoverExists
        {
            get
            {
                for (int i = 0; i < movingPieces.Count; i++)
                {
                    if (movingPieces[i].Piece != null
                        && movingPieces[i].Piece.ParentPiece == basePlaceable
                        && movingPieces[i].Permanent)
                        return true;
                }
                return false;
            }
        }

        private bool HasTemporaryAttachment()
        {
            for (int i = 0; i < movingPieces.Count; i++)
            {
                if (movingPieces[i].Piece != null
                    && movingPieces[i].Piece.ParentPiece == basePlaceable
                    && !movingPieces[i].Permanent)
                    return true;
            }
            return false;
        }

        private bool IsAlreadyAttached(Placeable piece)
        {
            for (int i = 0; i < movingPieces.Count; i++)
            {
                if (movingPieces[i].Piece == piece && piece.ParentPiece == basePlaceable)
                    return true;
            }
            return false;
        }

        private void MoveAttachedPiecesToHead()
        {
            for (int i = movingPieces.Count - 1; i >= 0; i--)
            {
                MovingPieceLink link = movingPieces[i];
                Placeable piece = link.Piece;
                if (piece == null || piece.ParentPiece != basePlaceable)
                {
                    // The game may detach a cover/payload if the player picks it up.
                    // Once the native parent relationship is gone, stop moving it.
                    movingPieces.RemoveAt(i);
                    continue;
                }

                piece.transform.position = headTransform.TransformPoint(link.HeadLocalPosition);
                piece.transform.rotation = headTransform.rotation * link.HeadLocalRotation;
                // Placeable.FixedUpdate restores localPosition when this value
                // differs, so keep its native attachment offset in sync.
                piece.relativeAttachPosition = piece.transform.localPosition;

                Rigidbody2D[] bodies = piece.GetComponentsInChildren<Rigidbody2D>(true);
                foreach (Rigidbody2D body in bodies)
                {
                    if (body != null)
                        body.position = body.transform.position;
                }
            }
        }

        private void PushBlocksAhead(Vector2 delta)
        {
            Vector2 direction = delta.normalized;
            Vector2 perpendicular = new Vector2(-direction.y, direction.x);
            Bounds movingBounds = GetMovingAssemblyBounds();
            float front = Vector2.Dot(movingBounds.center, direction) + ProjectedExtent(movingBounds.extents, direction);
            float laneCenter = Vector2.Dot(movingBounds.center, perpendicular);
            float laneHalfWidth = ProjectedExtent(movingBounds.extents, perpendicular);
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90f;
            Vector2 scanSize = new Vector2(Mathf.Max(0.8f, laneHalfWidth * 2f + 0.12f), 0.14f);

            HashSet<Placeable> pushed = new HashSet<Placeable>();
            List<Transform> toMove = new List<Transform>();

            for (int iteration = 0; iteration < 32; iteration++)
            {
                Vector2 scanCenter = direction * (front + 0.035f) + perpendicular * laneCenter;
                Collider2D[] hits = Physics2D.OverlapBoxAll(scanCenter, scanSize, angle);
                float nextFront = front;
                bool found = false;
                bool blockedBySetPiece = false;

                foreach (Collider2D hit in hits)
                {
                    if (hit == null)
                        continue;

                    Placeable candidate = hit.GetComponentInParent<Placeable>();
                    if (candidate == null || candidate == basePlaceable)
                        continue;

                    MultipiecePart part = candidate as MultipiecePart;
                    if (part != null && part.MainBlock != null)
                        candidate = part.MainBlock;

                    if (candidate == null || candidate == basePlaceable || IsAlreadyAttached(candidate))
                        continue;
                    if (candidate.isSetPiece)
                    {
                        blockedBySetPiece = true;
                        break;
                    }
                    if (candidate.transform == transform || candidate.transform.IsChildOf(transform))
                        continue;
                    if (!candidate.Placed || candidate.PickedUp || candidate.MarkedForDestruction || candidate.Placing)
                        continue;
                    if (candidate.ParentPiece != null && candidate.ParentPiece != basePlaceable)
                        continue;

                    found = true;
                    if (pushed.Add(candidate))
                        toMove.Add(candidate.transform);

                    Bounds candidateBounds = GetColliderBounds(candidate.transform);
                    float candidateFront = Vector2.Dot(candidateBounds.center, direction)
                        + ProjectedExtent(candidateBounds.extents, direction);
                    if (candidateFront > nextFront)
                        nextFront = candidateFront;
                }

                if (blockedBySetPiece)
                    return;
                if (!found || nextFront <= front + 0.005f)
                    break;
                front = nextFront;
            }

            foreach (Transform item in toMove)
            {
                if (item == null)
                    continue;

                item.position += (Vector3)delta;
                Rigidbody2D[] bodies = item.GetComponentsInChildren<Rigidbody2D>(true);
                foreach (Rigidbody2D body in bodies)
                {
                    if (body != null)
                        body.position = body.transform.position;
                }
            }

            if (toMove.Count > 0)
                Physics2D.SyncTransforms();
        }

        private Bounds GetMovingAssemblyBounds()
        {
            Bounds bounds = GetColliderBounds(headTransform);
            for (int i = 0; i < movingPieces.Count; i++)
            {
                MovingPieceLink link = movingPieces[i];
                if (link.Piece == null || link.Piece.ParentPiece != basePlaceable)
                    continue;

                bounds.Encapsulate(GetColliderBounds(link.Piece.transform));
            }
            return bounds;
        }

        private static Bounds GetColliderBounds(Transform root)
        {
            Collider2D[] colliders = root.GetComponentsInChildren<Collider2D>(true);
            Bounds bounds = new Bounds(root.position, Vector3.one);
            bool hasBounds = false;

            foreach (Collider2D collider in colliders)
            {
                if (collider == null || !collider.enabled || collider.isTrigger)
                    continue;
                if (!hasBounds)
                {
                    bounds = collider.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(collider.bounds);
                }
            }
            return bounds;
        }

        private static float ProjectedExtent(Vector3 extents, Vector2 axis)
        {
            return Mathf.Abs(axis.x) * extents.x + Mathf.Abs(axis.y) * extents.y;
        }

        private void DetachTemporaryPieces()
        {
            DetachPieces(permanent: false);
        }

        private void DetachAllMovingPieces()
        {
            DetachPieces(permanent: null);
        }

        private void DetachPieces(bool? permanent)
        {
            for (int i = movingPieces.Count - 1; i >= 0; i--)
            {
                MovingPieceLink link = movingPieces[i];
                if (permanent.HasValue && link.Permanent != permanent.Value)
                    continue;

                Placeable piece = link.Piece;
                if (piece != null && basePlaceable != null && piece.ParentPiece == basePlaceable)
                {
                    basePlaceable.DetachPiece(piece, removeFromGroup: false);
                    piece.transform.SetParent(link.OriginalParent, true);
                    Rigidbody2D[] bodies = piece.GetComponentsInChildren<Rigidbody2D>(true);
                    foreach (Rigidbody2D body in bodies)
                    {
                        if (body != null)
                            body.position = body.transform.position;
                    }
                }
                movingPieces.RemoveAt(i);
            }
        }

        private void ResetHeadToRetracted()
        {
            headTransform.localPosition = retractedHeadLocalPosition;
            headBody.position = headTransform.position;
            targetHeadLocalPosition = retractedHeadLocalPosition;
            MoveAttachedPiecesToHead();
            DetachTemporaryPieces();
            isExtended = false;
            isMoving = false;
            stickyFaceCovered = permanentCoverExists;
            nextAllowedTriggerTime = Time.time;
            ResetHeadMotionTracking();
            UpdateRod();
            Physics2D.SyncTransforms();
        }

        private void UpdateRod()
        {
            if (rodRenderer == null || headTransform == null)
                return;

            float extension = Mathf.Max(0f, headTransform.localPosition.y - 0.34f);
            rodRenderer.enabled = extension > 0.025f;
            rodRenderer.sortingLayerName = "MovingBlocks";
            rodRenderer.sortingOrder = 0;
            rodRenderer.transform.localPosition = new Vector3(0f, 0.5f + extension * 0.5f, 0f);
            rodRenderer.transform.localScale = new Vector3(0.22f, Mathf.Max(extension, 0.01f), 1f);
            UpdateShaftCollider();
        }

        public bool IsMovingSurface(Placeable placeable)
        {
            if (placeable == null || basePlaceable == null
                || !basePlaceable.Placed || basePlaceable.PickedUp || basePlaceable.Placing)
                return false;

            // UCH's HoneyPiece checks IsMobileBlock while deciding whether a
            // second honey connection may join an existing moving group. The
            // payload remains a moving mechanism even while its piston is idle.
            if (placeable == basePlaceable || placeable.transform.IsChildOf(basePlaceable.transform))
                return true;

            for (int i = 0; i < movingPieces.Count; i++)
            {
                Placeable root = movingPieces[i].Piece;
                if (root == null || root.ParentPiece != basePlaceable)
                    continue;
                if (placeable == root || placeable.transform.IsChildOf(root.transform))
                    return true;

                if (root.Group != null && placeable.Group == root.Group
                    && root.Group.IsConnected(placeable) != null)
                    return true;
            }
            return false;
        }

        public PhysicsModifier GetPlatformMotionModifier()
        {
            if (platformMotion == null)
                return null;

            if (headVelocity.sqrMagnitude > 0.000001f)
            {
                platformMotion.Direction = headVelocity.normalized;
                platformMotion.Magnitude = headVelocity.magnitude;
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

        private void ResetHeadMotionTracking()
        {
            headVelocity = Vector2.zero;
            if (headTransform != null)
            {
                lastHeadWorldPosition = headTransform.position;
                hasLastHeadWorldPosition = true;
            }
            else
            {
                lastHeadWorldPosition = Vector2.zero;
                hasLastHeadWorldPosition = false;
            }
            GetPlatformMotionModifier();
        }

        private void UpdateHeadMotionTracking()
        {
            if (headTransform == null || Time.fixedDeltaTime <= 0f)
            {
                ResetHeadMotionTracking();
                return;
            }

            Vector2 currentPosition = headTransform.position;
            if (!hasLastHeadWorldPosition)
            {
                headVelocity = Vector2.zero;
                hasLastHeadWorldPosition = true;
            }
            else
            {
                headVelocity = (currentPosition - lastHeadWorldPosition) / Time.fixedDeltaTime;
            }

            lastHeadWorldPosition = currentPosition;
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
                ResetHeadMotionTracking();
            }
            else if (!pauseEvent.Paused && paused)
            {
                paused = false;
                nextAllowedTriggerTime += Time.time - pauseStartedAt;
                ResetHeadMotionTracking();
            }
        }
    }
}
