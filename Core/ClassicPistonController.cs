using System;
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
        public bool stickyHeadEnabled = true;
        public bool useEaseInOut;
        public bool allowIndependentMobileGroupCapture;

        private sealed class ColliderIgnoreState
        {
            public Collider2D HostCollider;
            public Collider2D PayloadCollider;
            public bool WasIgnored;
        }

        private sealed class MovingPieceLink
        {
            public Placeable Piece;
            public Transform OriginalParent;
            public Placeable OriginalParentPiece;
            public Vector3 HeadLocalPosition;
            public Quaternion HeadLocalRotation;
            public bool Permanent;
            public bool AttachmentRoot;
            public bool IndependentMobileGroup;
            public AttachmentGroup OriginalGroup;
            public Vector3 OriginalRelativeAttachPosition;
            public List<ColliderIgnoreState> HeadCollisionStates;
        }

        private ClassicPistonBlock customBlock;
        private Placeable basePlaceable;
        private Transform headTransform;
        private Rigidbody2D headBody;
        private BoxCollider2D headCollider;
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

        private bool isExtended;
        private bool isMoving;
        private bool stickyFaceCovered;
        private bool paused;
        private bool registeredPauseListener;
        private float pauseStartedAt;
        private Vector3 movementStartLocalPosition;
        private float movementElapsed;
        private float movementDuration;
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
            ResetHeadMotionTracking();
            movementStartLocalPosition = retractedHeadLocalPosition;
            movementElapsed = 0f;
            movementDuration = 0f;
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
                // The original ClassicPiston captures a 1x1 cap as a permanent
                // non-pulling cover. ClassicPistonBlock_2 deliberately skips all
                // automatic head capture so its push behavior can be tested with
                // a separately honey-connected vanilla block/group.
                stickyFaceCovered = stickyHeadEnabled
                    && TryAttachFrontBlock(permanentCover: true);
                isExtended = true;
                targetHeadLocalPosition = retractedHeadLocalPosition + Vector3.up * moveDistance;
            }
            else
            {
                if (stickyHeadEnabled && !stickyFaceCovered)
                    stickyFaceCovered = TryAttachFrontBlock(permanentCover: false);

                isExtended = false;
                targetHeadLocalPosition = retractedHeadLocalPosition;
            }

            BeginHeadMovement();
        }

        private void BeginHeadMovement()
        {
            if (headTransform == null)
            {
                isMoving = false;
                return;
            }

            movementStartLocalPosition = headTransform.localPosition;
            movementElapsed = 0f;
            float distance = Vector3.Distance(movementStartLocalPosition, targetHeadLocalPosition);
            if (useEaseInOut)
            {
                // SmoothStep's peak derivative is 1.5. This duration keeps the
                // center speed near moveSpeed instead of making a 5-cell stroke
                // disproportionately fast in its middle.
                movementDuration = Mathf.Max(
                    Time.fixedDeltaTime,
                    distance * 1.5f / Mathf.Max(0.01f, moveSpeed)
                );
            }
            else
            {
                movementDuration = 0f;
            }

            isMoving = distance > 0.005f;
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
            SyncIndependentMobileGroupsToHead();

            // UCH can add new honey links to the mobile AttachmentGroup after
            // the head has already caught its first block. Register those new
            // payload members too; otherwise UCH parents them to the piston
            // base, but this controller never moves/releases them with the head.
            SyncCapturedGroupMembers();

            if (isMoving)
            {
                Vector3 currentLocalPosition = headTransform.localPosition;
                Vector3 nextLocalPosition;
                if (useEaseInOut)
                {
                    movementElapsed = Mathf.Min(movementElapsed + Time.fixedDeltaTime, movementDuration);
                    float t = movementDuration > 0f
                        ? Mathf.Clamp01(movementElapsed / movementDuration)
                        : 1f;
                    float easedT = t * t * (3f - 2f * t);
                    nextLocalPosition = Vector3.Lerp(movementStartLocalPosition, targetHeadLocalPosition, easedT);
                }
                else
                {
                    nextLocalPosition = Vector3.MoveTowards(
                        currentLocalPosition,
                        targetHeadLocalPosition,
                        moveSpeed * Time.fixedDeltaTime
                    );
                }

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

                    // The five-cell piston checks only for an independent mobile
                    // group on every fixed step. This captures a second piston at
                    // the point where it is first contacted, even if that happens
                    // several cells before the final endpoint. Ordinary/static
                    // blocks keep the existing endpoint capture behavior.
                    if (isExtended && allowIndependentMobileGroupCapture
                        && stickyHeadEnabled && !stickyFaceCovered)
                    {
                        stickyFaceCovered = TryAttachFrontBlock(
                            permanentCover: false,
                            independentMobileGroupsOnly: true
                        );
                    }
                }

                if (Vector3.Distance(nextLocalPosition, targetHeadLocalPosition) <= 0.005f)
                {
                    headTransform.localPosition = targetHeadLocalPosition;
                    headBody.position = headTransform.position;
                    MoveAttachedPiecesToHead();
                    Physics2D.SyncTransforms();
                    isMoving = false;
                    movementElapsed = 0f;
                    movementDuration = 0f;
                    movementStartLocalPosition = targetHeadLocalPosition;
                    nextAllowedTriggerTime = Time.time + Mathf.Max(0f, cooldown);

                    if (isExtended && stickyHeadEnabled && !stickyFaceCovered)
                        stickyFaceCovered = TryAttachFrontBlock(permanentCover: false);
                    else if (!isExtended)
                    {
                        DetachTemporaryPieces();
                        stickyFaceCovered = stickyHeadEnabled && permanentCoverExists;
                    }
                }
            }

            UpdateHeadMotionTracking();
            UpdateRod();
        }

        private bool TryAttachFrontBlock(bool permanentCover, bool independentMobileGroupsOnly = false)
        {
            if (!stickyHeadEnabled)
                return false;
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
                if (candidate.ParentPiece != null && candidate.ParentPiece != basePlaceable
                    && (candidate.Group == null || candidate.ParentPiece.Group != candidate.Group))
                    continue;
                if (IsAlreadyAttached(candidate))
                    continue;
                if (allowIndependentMobileGroupCapture && basePlaceable.Group != null
                    && candidate.Group == basePlaceable.Group)
                    continue;
                if (independentMobileGroupsOnly && !IsIndependentMobileGroupCandidate(candidate))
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

        private bool IsIndependentMobileGroupCandidate(Placeable candidate)
        {
            if (candidate == null || basePlaceable == null || candidate == basePlaceable)
                return false;
            if (candidate.Group == basePlaceable.Group)
                return false;

            // A group with a TopParent has already been classified by UCH as
            // mobile. If there is no AttachmentGroup, use the Placeable's own
            // IsMobileBlock result (for an unglued piston).
            if (candidate.Group != null)
                return candidate.Group.TopParent != null;
            return candidate.IsMobileBlock;
        }

        private bool AttachPieceToHead(Placeable piece, bool permanent)
        {
            if (piece == null || basePlaceable == null || IsAlreadyAttached(piece))
                return piece != null && IsAlreadyAttached(piece);

            AttachmentGroup payloadGroup = piece.Group;
            AttachmentGroup pistonGroup = basePlaceable.Group;

            // UCH does not merge two independent mobile AttachmentGroups: their
            // TopParent roots conflict. The one-cell piston keeps the original
            // behavior. The five-cell piston can instead carry the OTHER group's
            // root as a temporary transform child while leaving its AttachmentGroup,
            // ParentPiece graph and own piston controller untouched.
            if (allowIndependentMobileGroupCapture && payloadGroup != pistonGroup)
            {
                Placeable independentRoot = payloadGroup != null
                    ? payloadGroup.TopParent
                    : (piece.IsMobileBlock ? piece : null);

                if (independentRoot != null && independentRoot != basePlaceable
                    && (payloadGroup == null || independentRoot.Group == payloadGroup))
                {
                    return AttachIndependentMobileGroupToHead(independentRoot, payloadGroup);
                }
            }

            if (payloadGroup != null && payloadGroup != pistonGroup
                && payloadGroup.TopParent != null && payloadGroup.TopParent != basePlaceable)
                return false;

            List<Placeable> groupPieces = CollectAttachmentGroupPieces(piece, payloadGroup);
            List<MovingPieceLink> snapshots = new List<MovingPieceLink>();
            foreach (Placeable member in groupPieces)
            {
                if (member == null || member == basePlaceable || member.MarkedForDestruction)
                    continue;

                snapshots.Add(new MovingPieceLink
                {
                    Piece = member,
                    OriginalParent = member.transform.parent,
                    OriginalParentPiece = member.ParentPiece,
                    HeadLocalPosition = headTransform.InverseTransformPoint(member.transform.position),
                    HeadLocalRotation = Quaternion.Inverse(headTransform.rotation) * member.transform.rotation,
                    Permanent = permanent,
                    AttachmentRoot = member == piece
                });
            }
            if (snapshots.Count == 0)
                return false;

            // Preserve the honey graph while detaching normal members from their
            // old transform parents. Otherwise AttachPiece may remove the node
            // from its old group before MergeGroups has copied that group.
            foreach (MovingPieceLink snapshot in snapshots)
            {
                Placeable member = snapshot.Piece;
                if (member != null && !member.AttachesToParent
                    && member.ParentPiece != null && member.ParentPiece != basePlaceable)
                {
                    member.ParentPiece.DetachPiece(member, removeFromGroup: false);
                }
            }

            // Join the payload's existing honey group to the piston group. The
            // piston is mobile even while idle, so it becomes the group's root.
            if (pistonGroup == null)
            {
                new AttachmentGroup(basePlaceable, piece);
                pistonGroup = basePlaceable.Group;
            }
            else if (payloadGroup != pistonGroup || !HasDirectAttachmentLink(pistonGroup, basePlaceable, piece))
            {
                pistonGroup.AddLink(basePlaceable, piece);
            }

            if (payloadGroup != null && payloadGroup != pistonGroup)
            {
                AttachmentGroup merged = AttachmentGroup.MergeGroups(pistonGroup, payloadGroup);
                if (merged == null)
                {
                    foreach (MovingPieceLink snapshot in snapshots)
                    {
                        Placeable member = snapshot.Piece;
                        if (member != null && member.ParentPiece == basePlaceable)
                            basePlaceable.DetachPiece(member, removeFromGroup: false);
                        RestoreOriginalParent(snapshot);
                    }
                    return false;
                }
                pistonGroup = merged;
            }

            // A new AttachmentGroup constructor creates the graph but does not
            // parent its first pair. MergeGroups parents existing group nodes.
            if (!piece.AttachesToParent && piece.ParentPiece != basePlaceable)
                basePlaceable.AttachPiece(piece);

            foreach (MovingPieceLink snapshot in snapshots)
            {
                Placeable member = snapshot.Piece;
                if (member == null)
                    continue;
                if (!member.AttachesToParent && member.ParentPiece != basePlaceable)
                    basePlaceable.AttachPiece(member);

                if (member.ParentPiece == basePlaceable)
                {
                    member.relativeAttachPosition = member.transform.localPosition;
                    movingPieces.Add(snapshot);
                }
            }
            return true;
        }

        private bool AttachIndependentMobileGroupToHead(Placeable mobileRoot, AttachmentGroup originalGroup)
        {
            if (mobileRoot == null || basePlaceable == null || headTransform == null || headCollider == null)
                return false;
            if (!mobileRoot.Placed || mobileRoot.PickedUp || mobileRoot.Placing || mobileRoot.MarkedForDestruction)
                return false;

            // A group's TopParent must be a root Placeable. Do not reparent a
            // child that still belongs to some unrelated ParentPiece hierarchy.
            if (mobileRoot.ParentPiece != null)
                return false;
            if (mobileRoot == basePlaceable || mobileRoot.transform == transform
                || mobileRoot.transform.IsChildOf(basePlaceable.transform))
                return false;
            if (originalGroup != null && (mobileRoot.Group != originalGroup || originalGroup.TopParent != mobileRoot))
                return false;

            MovingPieceLink link = new MovingPieceLink
            {
                Piece = mobileRoot,
                OriginalParent = mobileRoot.transform.parent,
                OriginalParentPiece = mobileRoot.ParentPiece,
                OriginalGroup = originalGroup,
                OriginalRelativeAttachPosition = mobileRoot.relativeAttachPosition,
                HeadLocalPosition = headTransform.InverseTransformPoint(mobileRoot.transform.position),
                HeadLocalRotation = Quaternion.Inverse(headTransform.rotation) * mobileRoot.transform.rotation,
                // A separate mobile piston/group is always temporary cargo, not
                // a permanent 1x1 head cover. It must be released after retraction.
                Permanent = false,
                AttachmentRoot = true,
                IndependentMobileGroup = true,
                HeadCollisionStates = new List<ColliderIgnoreState>()
            };

            // Avoid the head collider fighting the carried piston/group while it
            // is physically nested under this base. Preserve each prior ignore
            // state so release does not undo a collision rule owned by UCH.
            Collider2D[] payloadColliders = mobileRoot.GetComponentsInChildren<Collider2D>(true);
            List<Collider2D> hostColliders = new List<Collider2D> { headCollider };
            foreach (Collider2D baseCollider in basePlaceable.GetComponents<Collider2D>())
            {
                if (baseCollider != null && !hostColliders.Contains(baseCollider))
                    hostColliders.Add(baseCollider);
            }
            foreach (BoxCollider2D buttonCollider in buttonColliders)
            {
                if (buttonCollider != null && !hostColliders.Contains(buttonCollider))
                    hostColliders.Add(buttonCollider);
            }

            foreach (Collider2D hostCollider in hostColliders)
            {
                if (hostCollider == null)
                    continue;

                foreach (Collider2D payloadCollider in payloadColliders)
                {
                    if (payloadCollider == null || payloadCollider == hostCollider)
                        continue;

                    bool wasIgnored = Physics2D.GetIgnoreCollision(hostCollider, payloadCollider);
                    link.HeadCollisionStates.Add(new ColliderIgnoreState
                    {
                        HostCollider = hostCollider,
                        PayloadCollider = payloadCollider,
                        WasIgnored = wasIgnored
                    });
                    Physics2D.IgnoreCollision(hostCollider, payloadCollider, true);
                }
            }

            // IMPORTANT: do not call Placeable.AttachPiece and do not merge groups.
            // That would make UCH remove the root from its original group. Only
            // the Transform is parented temporarily; ParentPiece and Group stay as-is.
            mobileRoot.transform.SetParent(basePlaceable.transform, true);
            movingPieces.Add(link);
            SyncIndependentGroupBodies(mobileRoot);
            Physics2D.SyncTransforms();
            return true;
        }

        private void RestoreIndependentGroupHeadCollisions(MovingPieceLink link)
        {
            if (link == null || link.HeadCollisionStates == null)
                return;

            foreach (ColliderIgnoreState state in link.HeadCollisionStates)
            {
                if (state != null && state.HostCollider != null && state.PayloadCollider != null)
                    Physics2D.IgnoreCollision(state.HostCollider, state.PayloadCollider, state.WasIgnored);
            }
            link.HeadCollisionStates.Clear();
        }

        private static void SyncIndependentGroupBodies(Placeable root)
        {
            if (root == null)
                return;

            Rigidbody2D[] bodies = root.GetComponentsInChildren<Rigidbody2D>(true);
            foreach (Rigidbody2D body in bodies)
            {
                if (body != null)
                    body.position = body.transform.position;
            }
        }

        private void RestoreIndependentMobileGroup(MovingPieceLink link)
        {
            Placeable piece = link != null ? link.Piece : null;
            if (piece == null)
                return;

            piece.transform.SetParent(link.OriginalParent, true);
            piece.relativeAttachPosition = link.OriginalRelativeAttachPosition;
            RestoreIndependentGroupHeadCollisions(link);
            SyncIndependentGroupBodies(piece);
        }

        private static bool HasDirectAttachmentLink(AttachmentGroup group, Placeable a, Placeable b)
        {
            if (group == null || a == null || b == null)
                return false;
            foreach (AttachmentLink link in group.links)
            {
                if (link.Top == null || link.Bottom == null)
                    continue;
                if ((link.Top.Piece == a && link.Bottom.Piece == b)
                    || (link.Top.Piece == b && link.Bottom.Piece == a))
                    return true;
            }
            return false;
        }

        private static List<Placeable> CollectAttachmentGroupPieces(Placeable root, AttachmentGroup group)
        {
            HashSet<Placeable> unique = new HashSet<Placeable>();
            List<Placeable> result = new List<Placeable>();
            Action<Placeable> add = candidate =>
            {
                if (candidate != null && unique.Add(candidate))
                    result.Add(candidate);
            };

            add(root);
            if (group != null && group.links != null)
            {
                foreach (AttachmentLink link in group.links)
                {
                    if (link.Top != null)
                        add(link.Top.Piece);
                    if (link.Bottom != null)
                        add(link.Bottom.Piece);
                }
            }
            return result;
        }

        private void SyncCapturedGroupMembers()
        {
            if (basePlaceable == null || basePlaceable.Group == null || headTransform == null || movingPieces.Count == 0)
                return;

            List<MovingPieceLink> roots = new List<MovingPieceLink>();
            foreach (MovingPieceLink link in movingPieces)
            {
                if (link != null && link.AttachmentRoot && !link.IndependentMobileGroup && link.Piece != null)
                    roots.Add(link);
            }

            foreach (MovingPieceLink rootLink in roots)
            {
                List<Placeable> connectedPieces = CollectConnectedPayloadPieces(
                    rootLink.Piece,
                    basePlaceable.Group,
                    basePlaceable
                );

                foreach (Placeable member in connectedPieces)
                {
                    if (member == null || member == basePlaceable || member.ParentPiece != basePlaceable)
                        continue;
                    if (IsTrackedMovingPiece(member))
                        continue;

                    // A newly added member is attached to the mobile group by
                    // UCH's AttachmentGroup.AddLink, which parents it directly
                    // to the group's TopParent (the piston base). Its pre-link
                    // parent was therefore not the piston; on release it should
                    // remain at the position where the head leaves it.
                    movingPieces.Add(new MovingPieceLink
                    {
                        Piece = member,
                        OriginalParent = null,
                        OriginalParentPiece = null,
                        HeadLocalPosition = headTransform.InverseTransformPoint(member.transform.position),
                        HeadLocalRotation = Quaternion.Inverse(headTransform.rotation) * member.transform.rotation,
                        Permanent = rootLink.Permanent,
                        AttachmentRoot = false
                    });
                }
            }
        }

        private bool IsTrackedMovingPiece(Placeable piece)
        {
            for (int i = 0; i < movingPieces.Count; i++)
            {
                if (movingPieces[i].Piece == piece)
                    return true;
            }
            return false;
        }

        private static List<Placeable> CollectConnectedPayloadPieces(
            Placeable root,
            AttachmentGroup group,
            Placeable stopAt)
        {
            List<Placeable> result = new List<Placeable>();
            if (root == null || group == null)
                return result;

            HashSet<Placeable> visited = new HashSet<Placeable>();
            Queue<Placeable> queue = new Queue<Placeable>();
            queue.Enqueue(root);
            visited.Add(root);

            while (queue.Count > 0)
            {
                Placeable current = queue.Dequeue();
                if (current == null || current == stopAt)
                    continue;

                result.Add(current);
                foreach (AttachmentNode node in group.FindNodesForPlaceable(current))
                {
                    if (node == null || node.Links == null)
                        continue;

                    foreach (AttachmentLink link in node.Links)
                    {
                        if (link.Top == null || link.Bottom == null)
                            continue;

                        Placeable neighbour = link.Top.Piece == current
                            ? link.Bottom.Piece
                            : link.Top.Piece;
                        if (neighbour == null || neighbour == stopAt || !visited.Add(neighbour))
                            continue;

                        queue.Enqueue(neighbour);
                    }
                }
            }

            return result;
        }

        private static void RestoreOriginalParent(MovingPieceLink link)
        {
            Placeable piece = link != null ? link.Piece : null;
            if (piece == null)
                return;

            if (link.OriginalParentPiece != null && link.OriginalParentPiece != piece)
            {
                if (piece.ParentPiece != link.OriginalParentPiece)
                    link.OriginalParentPiece.AttachPiece(piece);
            }
            else
            {
                piece.transform.SetParent(link.OriginalParent, true);
                piece.relativeAttachPosition = piece.transform.localPosition;
            }

            Rigidbody2D[] bodies = piece.GetComponentsInChildren<Rigidbody2D>(true);
            foreach (Rigidbody2D body in bodies)
            {
                if (body != null)
                    body.position = body.transform.position;
            }
        }

        private bool permanentCoverExists
        {
            get
            {
                for (int i = 0; i < movingPieces.Count; i++)
                {
                    if (movingPieces[i].Piece != null
                        && IsMovingLinkAttachedToThisPiston(movingPieces[i])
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
                    && IsMovingLinkAttachedToThisPiston(movingPieces[i])
                    && !movingPieces[i].Permanent)
                    return true;
            }
            return false;
        }

        private bool IsMovingLinkAttachedToThisPiston(MovingPieceLink link)
        {
            if (link == null || link.Piece == null)
                return false;
            if (link.IndependentMobileGroup)
                return link.Piece.transform.IsChildOf(basePlaceable.transform);
            return link.Piece.ParentPiece == basePlaceable;
        }

        private bool IsAlreadyAttached(Placeable piece)
        {
            if (piece == null)
                return false;

            for (int i = 0; i < movingPieces.Count; i++)
            {
                MovingPieceLink link = movingPieces[i];
                if (link.Piece == piece && IsMovingLinkAttachedToThisPiston(link))
                    return true;
                if (link.IndependentMobileGroup && link.Piece != null
                    && piece.transform.IsChildOf(link.Piece.transform)
                    && IsMovingLinkAttachedToThisPiston(link))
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
                if (piece == null)
                {
                    movingPieces.RemoveAt(i);
                    continue;
                }

                if (link.IndependentMobileGroup)
                {
                    // The separate group root stays outside the host AttachmentGroup.
                    // Only its Transform follows the head; its own Group, ParentPiece
                    // and controller remain intact throughout the temporary carry.
                    if (!piece.transform.IsChildOf(basePlaceable.transform)
                        || piece.ParentPiece != link.OriginalParentPiece
                        || (piece.Group != null && piece.Group.TopParent != piece))
                    {
                        RestoreIndependentMobileGroup(link);
                        movingPieces.RemoveAt(i);
                        continue;
                    }

                    piece.transform.position = headTransform.TransformPoint(link.HeadLocalPosition);
                    piece.transform.rotation = headTransform.rotation * link.HeadLocalRotation;
                    SyncIndependentGroupBodies(piece);
                    continue;
                }

                if (piece.ParentPiece != basePlaceable)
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

        private void SyncIndependentMobileGroupsToHead()
        {
            for (int i = movingPieces.Count - 1; i >= 0; i--)
            {
                MovingPieceLink link = movingPieces[i];
                if (link == null || !link.IndependentMobileGroup)
                    continue;

                Placeable piece = link.Piece;
                if (piece == null)
                {
                    RestoreIndependentMobileGroup(link);
                    movingPieces.RemoveAt(i);
                    continue;
                }

                if (!piece.transform.IsChildOf(basePlaceable.transform)
                    || piece.ParentPiece != link.OriginalParentPiece
                    || (piece.Group != null && piece.Group.TopParent != piece))
                {
                    RestoreIndependentMobileGroup(link);
                    movingPieces.RemoveAt(i);
                    continue;
                }

                piece.transform.position = headTransform.TransformPoint(link.HeadLocalPosition);
                piece.transform.rotation = headTransform.rotation * link.HeadLocalRotation;
                SyncIndependentGroupBodies(piece);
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

            // Track every Placeable in a honey group, but move only the group's
            // top-level Transform(s). This prevents a child from being moved once
            // through its parent and a second time as an independent hit.
            HashSet<Placeable> pushedPieces = new HashSet<Placeable>();
            HashSet<Transform> scheduledRoots = new HashSet<Transform>();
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
                    // Anything already connected to the piston's own attachment
                    // group belongs to the base/its current head payload; it must
                    // not be mistaken for a new obstacle to push.
                    if (basePlaceable.Group != null && candidate.Group == basePlaceable.Group)
                        continue;
                    if (candidate.transform == transform || candidate.transform.IsChildOf(transform))
                        continue;
                    if (!candidate.Placed || candidate.PickedUp || candidate.MarkedForDestruction || candidate.Placing)
                        continue;
                    if (candidate.ParentPiece != null && candidate.ParentPiece != basePlaceable
                        && (candidate.Group == null || candidate.ParentPiece.Group != candidate.Group))
                        continue;

                    List<Placeable> groupPieces = CollectAttachmentGroupPieces(candidate, candidate.Group);
                    if (groupPieces.Count == 0)
                        groupPieces.Add(candidate);

                    bool alreadyScheduled = false;
                    foreach (Placeable member in groupPieces)
                    {
                        if (member == null)
                            continue;
                        if (member.isSetPiece)
                        {
                            blockedBySetPiece = true;
                            break;
                        }
                        if (pushedPieces.Contains(member))
                            alreadyScheduled = true;
                    }
                    if (blockedBySetPiece)
                        break;
                    if (alreadyScheduled)
                        continue;

                    HashSet<Placeable> groupSet = new HashSet<Placeable>();
                    foreach (Placeable member in groupPieces)
                    {
                        if (member != null)
                            groupSet.Add(member);
                    }
                    if (groupSet.Count == 0)
                        continue;

                    Bounds groupBounds = GetPiecesBounds(groupPieces);
                    float groupFront = Vector2.Dot(groupBounds.center, direction)
                        + ProjectedExtent(groupBounds.extents, direction);
                    if (groupFront > nextFront)
                        nextFront = groupFront;

                    foreach (Placeable member in groupSet)
                    {
                        pushedPieces.Add(member);
                        if (HasAncestorInSet(member.transform, groupSet))
                            continue;
                        if (scheduledRoots.Add(member.transform))
                            toMove.Add(member.transform);
                    }
                    found = true;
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

        private static bool HasAncestorInSet(Transform child, HashSet<Placeable> groupPieces)
        {
            if (child == null || groupPieces == null || groupPieces.Count == 0)
                return false;

            Transform parent = child.parent;
            while (parent != null)
            {
                Placeable parentPlaceable = parent.GetComponent<Placeable>();
                if (parentPlaceable != null && groupPieces.Contains(parentPlaceable))
                    return true;
                parent = parent.parent;
            }
            return false;
        }

        private static Bounds GetPiecesBounds(List<Placeable> pieces)
        {
            Bounds bounds = new Bounds();
            bool hasBounds = false;
            foreach (Placeable piece in pieces)
            {
                if (piece == null)
                    continue;

                Bounds pieceBounds = GetColliderBounds(piece.transform);
                if (!hasBounds)
                {
                    bounds = pieceBounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(pieceBounds);
                }
            }
            return hasBounds ? bounds : new Bounds(Vector3.zero, Vector3.one);
        }

        private Bounds GetMovingAssemblyBounds()
        {
            Bounds bounds = GetColliderBounds(headTransform);
            for (int i = 0; i < movingPieces.Count; i++)
            {
                MovingPieceLink link = movingPieces[i];
                if (link.Piece == null || !IsMovingLinkAttachedToThisPiston(link))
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
            List<MovingPieceLink> selected = new List<MovingPieceLink>();
            for (int i = movingPieces.Count - 1; i >= 0; i--)
            {
                MovingPieceLink link = movingPieces[i];
                if (!permanent.HasValue || link.Permanent == permanent.Value)
                    selected.Add(link);
            }
            if (selected.Count == 0)
                return;

            // Independent mobile groups were never merged into basePlaceable.Group.
            // Restore their original Transform parent directly and leave their
            // own UCH AttachmentGroup completely untouched.
            for (int i = selected.Count - 1; i >= 0; i--)
            {
                MovingPieceLink link = selected[i];
                if (!link.IndependentMobileGroup)
                    continue;

                RestoreIndependentMobileGroup(link);
                movingPieces.Remove(link);
                selected.RemoveAt(i);
            }

            if (selected.Count == 0)
            {
                Physics2D.SyncTransforms();
                return;
            }

            MovingPieceLink rootLink = null;
            foreach (MovingPieceLink link in selected)
            {
                if (link.AttachmentRoot)
                {
                    rootLink = link;
                    break;
                }
            }
            if (rootLink == null)
                rootLink = selected[0];

            // Detach the captured payload from the piston BEFORE rebuilding any
            // AttachmentGroup. While these Placeables are children of the piston,
            // the Harmony physics patch reports them as mobile. If UCH sees that
            // temporary state while constructing the released payload group, it
            // can incorrectly choose one of the payload blocks as TopParent.
            // Once the payload roots are detached, they are static again and the
            // rebuilt honey group has no stale moving root.
            foreach (MovingPieceLink link in selected)
            {
                Placeable piece = link.Piece;
                if (piece != null && basePlaceable != null && piece.ParentPiece == basePlaceable)
                    basePlaceable.DetachPiece(piece, removeFromGroup: false);
            }

            Placeable rootPiece = rootLink.Piece;
            if (rootPiece != null && basePlaceable != null)
                SplitAttachmentGroupAtLink(basePlaceable, rootPiece);

            // The split removes only the piston-to-payload bridge. The honey
            // links between payload blocks remain as a separate attachment group.
            foreach (MovingPieceLink link in selected)
            {
                RestoreOriginalParent(link);
                movingPieces.Remove(link);
            }
            Physics2D.SyncTransforms();
        }

        private static void SplitAttachmentGroupAtLink(Placeable basePiece, Placeable payloadRoot)
        {
            if (basePiece == null || payloadRoot == null || basePiece.Group == null
                || basePiece.Group != payloadRoot.Group)
                return;

            AttachmentGroup oldGroup = basePiece.Group;
            List<AttachmentLink> remainingLinks = new List<AttachmentLink>();
            HashSet<Placeable> nodes = new HashSet<Placeable>();
            bool removedBridge = false;

            foreach (AttachmentLink link in oldGroup.links)
            {
                Placeable a = link.Top != null ? link.Top.Piece : null;
                Placeable b = link.Bottom != null ? link.Bottom.Piece : null;
                if (a == null || b == null)
                    continue;

                nodes.Add(a);
                nodes.Add(b);
                bool bridge = (a == basePiece && b == payloadRoot) || (a == payloadRoot && b == basePiece);
                if (bridge && !removedBridge)
                {
                    removedBridge = true;
                    continue;
                }
                remainingLinks.Add(link);
            }
            if (!removedBridge)
                return;

            // Detach all graph nodes from their old UCH node lists before
            // creating the two independent groups. Placeable/Transform parents
            // have already been detached for the moving payload in DetachPieces.
            foreach (AttachmentLink link in oldGroup.links)
            {
                if (link.Top != null)
                    link.Top.Links.Clear();
                if (link.Bottom != null)
                    link.Bottom.Links.Clear();
            }
            oldGroup.links.Clear();
            foreach (Placeable node in nodes)
                node.Group = null;

            Dictionary<Placeable, List<Placeable>> adjacency = new Dictionary<Placeable, List<Placeable>>();
            foreach (Placeable node in nodes)
                adjacency[node] = new List<Placeable>();
            foreach (AttachmentLink link in remainingLinks)
            {
                Placeable a = link.Top.Piece;
                Placeable b = link.Bottom.Piece;
                adjacency[a].Add(b);
                adjacency[b].Add(a);
            }

            HashSet<Placeable> visited = new HashSet<Placeable>();
            foreach (Placeable startNode in nodes)
            {
                if (!visited.Add(startNode))
                    continue;

                List<Placeable> component = new List<Placeable>();
                Queue<Placeable> queue = new Queue<Placeable>();
                queue.Enqueue(startNode);
                while (queue.Count > 0)
                {
                    Placeable current = queue.Dequeue();
                    component.Add(current);
                    foreach (Placeable neighbour in adjacency[current])
                    {
                        if (visited.Add(neighbour))
                            queue.Enqueue(neighbour);
                    }
                }

                HashSet<Placeable> componentSet = new HashSet<Placeable>(component);
                List<AttachmentLink> componentLinks = new List<AttachmentLink>();
                foreach (AttachmentLink link in remainingLinks)
                {
                    if (componentSet.Contains(link.Top.Piece) && componentSet.Contains(link.Bottom.Piece))
                        componentLinks.Add(link);
                }
                if (componentLinks.Count == 0)
                    continue;

                // The piston-side component must keep the piston as its root.
                // All captured payload roots were detached before reaching this
                // method, so they no longer report IsMobileBlock and the payload
                // component is rebuilt as an ordinary stationary honey group.
                AttachmentLink seed = componentLinks[0];
                if (componentSet.Contains(basePiece))
                {
                    foreach (AttachmentLink link in componentLinks)
                    {
                        if (link.Top.Piece == basePiece || link.Bottom.Piece == basePiece)
                        {
                            seed = link;
                            break;
                        }
                    }
                }

                Placeable seedTop = seed.Top.Piece;
                Placeable seedBottom = seed.Bottom.Piece;
                if (componentSet.Contains(basePiece))
                {
                    Placeable neighbour = seedTop == basePiece ? seedBottom : seedTop;
                    AttachmentGroup pistonGroup = new AttachmentGroup(basePiece, neighbour);
                    RebuildRemainingLinks(pistonGroup, componentLinks, basePiece, neighbour);
                }
                else
                {
                    AttachmentGroup payloadGroup = new AttachmentGroup(seedTop, seedBottom);
                    RebuildRemainingLinks(payloadGroup, componentLinks, seedTop, seedBottom);
                }
            }
        }

        private static void RebuildRemainingLinks(
            AttachmentGroup rebuilt,
            List<AttachmentLink> componentLinks,
            Placeable seedA,
            Placeable seedB)
        {
            HashSet<Placeable> connected = new HashSet<Placeable>
            {
                seedA,
                seedB
            };
            List<AttachmentLink> pending = new List<AttachmentLink>(componentLinks);

            // Remove the seed edge, independent of its original Top/Bottom order.
            for (int i = 0; i < pending.Count; i++)
            {
                AttachmentLink link = pending[i];
                if ((link.Top.Piece == seedA && link.Bottom.Piece == seedB)
                    || (link.Top.Piece == seedB && link.Bottom.Piece == seedA))
                {
                    pending.RemoveAt(i);
                    break;
                }
            }

            bool progress = true;
            while (pending.Count > 0 && progress)
            {
                progress = false;
                for (int i = pending.Count - 1; i >= 0; i--)
                {
                    AttachmentLink link = pending[i];
                    Placeable a = link.Top.Piece;
                    Placeable b = link.Bottom.Piece;
                    if (connected.Contains(a) && !connected.Contains(b))
                    {
                        rebuilt.AddLinkNoAttach(a, b);
                        connected.Add(b);
                        pending.RemoveAt(i);
                        progress = true;
                    }
                    else if (connected.Contains(b) && !connected.Contains(a))
                    {
                        rebuilt.AddLinkNoAttach(b, a);
                        connected.Add(a);
                        pending.RemoveAt(i);
                        progress = true;
                    }
                    else if (connected.Contains(a) && connected.Contains(b))
                    {
                        // Preserve additional honey links/cycles as well.
                        rebuilt.AddLinkNoAttach(a, b);
                        pending.RemoveAt(i);
                        progress = true;
                    }
                }
            }

            if (pending.Count > 0)
                Debug.LogWarning("ClassicPiston: some honey links could not be restored after releasing the payload.");
        }

        private void ResetHeadToRetracted()
        {
            headTransform.localPosition = retractedHeadLocalPosition;
            headBody.position = headTransform.position;
            targetHeadLocalPosition = retractedHeadLocalPosition;
            movementStartLocalPosition = retractedHeadLocalPosition;
            movementElapsed = 0f;
            movementDuration = 0f;
            MoveAttachedPiecesToHead();
            DetachTemporaryPieces();
            isExtended = false;
            isMoving = false;
            stickyFaceCovered = stickyHeadEnabled && permanentCoverExists;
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
        }

        // True only for this controller's own Placeable. Other blocks in the
        // same UCH AttachmentGroup inherit this motion through ParentPiece and
        // GetPhysicsModifiers; they must NOT independently report IsMobileBlock.
        public bool IsMovingSurface(Placeable placeable)
        {
            return placeable != null
                && basePlaceable != null
                && placeable == basePlaceable
                && basePlaceable.Placed
                && !basePlaceable.PickedUp
                && !basePlaceable.Placing;
        }

        // UCH's AttachmentGroup expects one mobile root per attached group.
        // A ClassicPiston nested under another mobile Placeable can still add
        // its own motion to GetPhysicsModifiers (for the player standing on it),
        // but it must not become a second mobile root during group split/pickup.
        public bool IsMobileRootSurface(Placeable placeable)
        {
            if (!IsMovingSurface(placeable))
                return false;

            AttachmentGroup group = basePlaceable.Group;
            return group == null || group.TopParent == null || group.TopParent == basePlaceable;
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
