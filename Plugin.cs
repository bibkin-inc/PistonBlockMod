using System.Collections.Generic;
using BepInEx;
using CustomBlocks.Core;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;

namespace PistonBlockMod
{
    [BepInPlugin("com.biba.pistonblock", "Piston Block Mod", "1.0.0")]
    [BepInDependency("CustomBlocks", BepInDependency.DependencyFlags.HardDependency)]
    public class Plugin : BaseUnityPlugin
    {
        private void Awake()
        {
            CustomBlockRegistry.Register<PistonBlock>();
            Logger.LogInfo("Piston Block загружен!");
        }
    }

    public class PistonBlock : CustomBlock
    {
        public override int BasedId => 0;
        public override string BasePlaceableName => "01_1x1 Box";
        public override string BasePickableBlockName => "01_1x1 Box_Pick";
        public override Rect SpriteRect => new Rect(0, 0, 100, 100);
        public override Vector2 SpritePivot => new Vector2(0.5f, 0.5f);

        public const short NetActionToggle = 1;

        public override void FixSprite(Transform sprite_holder)
        {
            if (sprite_holder != null && sprite != null)
            {
                var sr = sprite_holder.GetComponent<SpriteRenderer>();
                if (sr != null)
                {
                    sr.sprite = sprite;
                }
            }
        }

        public override Placeable CreatePlaceablePrefab()
        {
            Placeable placeable = base.CreatePlaceablePrefab();
            placeable.alwaysMovingSpriteLayer = true;
            placeable.attachableWithGlue = true;

            var pb = placeable.gameObject.AddComponent<PistonBlock>();
            pb.alwaysMovingSpriteLayer = true;
            pb.attachableWithGlue = true;

            placeable.gameObject.AddComponent<PistonToggleController>();
            return placeable;
        }

        public override void OnPlace(Placeable placeable, int playerNumber, bool sendEvent, bool force = false)
        {
            base.OnPlace(placeable, playerNumber, sendEvent, force);
            placeable.attachableWithGlue = true;
            if (placeable == RealPlaceable)
            {
                GetComponent<PistonToggleController>()?.OnBlockPlaced();
            }
        }

        public override void OnNetworkEvent(MsgCustomBlockEvent e)
        {
            if (e.Action == NetActionToggle)
            {
                GetComponent<PistonToggleController>()?.ExecuteToggle();
            }
        }
    }

    public class PistonToggleController : MonoBehaviour
    {
        private static readonly AccessTools.FieldRef<Placeable, bool> DisabledFieldRef =
            AccessTools.FieldRefAccess<Placeable, bool>("disabled");

        public float moveDistance = 5f;
        public float moveSpeed = 12f;
        public float cooldown = 0.4f;

        private PistonBlock customBlock;
        private Placeable realPlaceable;
        private Rigidbody2D rb;

        private Vector3 startPos;
        private Quaternion startRot;
        private Vector3 targetPos;

        private bool isExtended = false;
        private bool isMoving = false;
        private bool hasSavedStartPos = false;
        private float lastTriggerTime = -10f;

        private readonly List<BoxCollider2D> buttonColliders = new List<BoxCollider2D>();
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
        }

        private void Start()
        {
            Transform solidTransform = transform.Find("SolidCollider");
            BoxCollider2D mainCol = solidTransform != null ? solidTransform.GetComponent<BoxCollider2D>() : null;

            if (mainCol == null)
            {
                foreach (var col in GetComponentsInChildren<BoxCollider2D>(true))
                {
                    if (!col.isTrigger)
                    {
                        mainCol = col;
                        break;
                    }
                }
            }

            Vector2 size = mainCol != null ? mainCol.size : Vector2.one;
            Vector2 center = mainCol != null
                ? (Vector2)transform.InverseTransformPoint(mainCol.transform.TransformPoint(mainCol.offset))
                : Vector2.zero;

            float halfX = size.x * 0.5f;
            float halfY = size.y * 0.5f;
            float thickness = 0.25f;

            CreateButtonTrigger("LeftButton", center + new Vector2(-halfX - thickness * 0.35f, -0.05f), new Vector2(thickness, size.y * 0.7f));
            CreateButtonTrigger("RightButton", center + new Vector2(halfX + thickness * 0.35f, -0.05f), new Vector2(thickness, size.y * 0.7f));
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
            buttonColliders.Add(col);

            PistonButtonSensor sensor = btnObj.AddComponent<PistonButtonSensor>();
            sensor.controller = this;
        }

        private void SetButtonsActive(bool active)
        {
            for (int i = 0; i < buttonColliders.Count; i++)
            {
                if (buttonColliders[i] != null && buttonColliders[i].enabled != active)
                {
                    buttonColliders[i].enabled = active;
                }
            }
        }

        private void EnsureRigidbody(bool active)
        {
            if (active)
            {
                if (rb == null)
                {
                    rb = gameObject.AddComponent<Rigidbody2D>();
                    rb.bodyType = RigidbodyType2D.Kinematic;
                    rb.useFullKinematicContacts = true;
                }
                rb.simulated = true;
            }
            else
            {
                if (rb != null)
                {
                    Destroy(rb);
                    rb = null;
                }
            }
        }

        public void OnBlockPlaced()
        {
            startPos = transform.position;
            startRot = transform.rotation;
            hasSavedStartPos = true;
            isExtended = false;
            isMoving = false;
            EnsureRigidbody(false);
            SetButtonsActive(false);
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
            }
            else if (!NetworkClient.active)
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

            EnsureRigidbody(true);
            AttachHoneyAndGluedBlocks();

            isExtended = !isExtended;
            targetPos = isExtended
                ? startPos + (transform.up * moveDistance)
                : startPos;

            isMoving = true;
        }

        private void FixedUpdate()
        {
            if (realPlaceable == null || !realPlaceable.Placed || realPlaceable.PickedUp || realPlaceable.Placing)
            {
                SetButtonsActive(false);
                return;
            }

            bool playPhase = IsPlayPhase();

            if (!playPhase)
            {
                SetButtonsActive(false);

                if (isMoving || isExtended)
                {
                    DetachAllObjects();
                    isMoving = false;
                    isExtended = false;

                    if (hasSavedStartPos)
                    {
                        transform.position = startPos;
                        transform.rotation = startRot;
                    }
                }
                EnsureRigidbody(false);
                return;
            }

            SetButtonsActive(true);
            EnsureRigidbody(true);

            if (!isMoving) return;

            if (IsPlaceableDisabled())
            {
                DetachAllObjects();
                isMoving = false;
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
                DetachAllObjects();
            }
        }

        private void AttachHoneyAndGluedBlocks()
        {
            attachedObjects.Clear();
            originalParents.Clear();

            Queue<Transform> toCheck = new Queue<Transform>();
            HashSet<Transform> visited = new HashSet<Transform>();

            toCheck.Enqueue(transform);
            visited.Add(transform);

            while (toCheck.Count > 0)
            {
                Transform current = toCheck.Dequeue();
                bool currentIsPiston = (current == transform);
                HoneyPiece currentHoney = current.GetComponentInChildren<HoneyPiece>(true);

                if (currentHoney != null)
                {
                    if (currentHoney.MainBlock != null && currentHoney.MainBlock != realPlaceable)
                    {
                        TryAttachRoot(currentHoney.MainBlock.transform, visited, toCheck);
                    }
                    if (currentHoney.transform.parent != null)
                    {
                        Placeable parentPlaceable = currentHoney.transform.parent.GetComponentInParent<Placeable>();
                        if (parentPlaceable != null && parentPlaceable != realPlaceable)
                        {
                            TryAttachRoot(parentPlaceable.transform, visited, toCheck);
                        }
                    }
                }

                Bounds combinedBounds = new Bounds(current.position, Vector3.one);
                bool hasBounds = false;
                foreach (var c in current.GetComponentsInChildren<Collider2D>(true))
                {
                    if (currentIsPiston && c.isTrigger) continue;
                    if (!hasBounds)
                    {
                        combinedBounds = c.bounds;
                        hasBounds = true;
                    }
                    else
                    {
                        combinedBounds.Encapsulate(c.bounds);
                    }
                }

                Vector2 checkCenter = combinedBounds.center;
                Vector2 checkSize = (Vector2)combinedBounds.size + new Vector2(0.35f, 0.35f);

                Collider2D[] hits = Physics2D.OverlapBoxAll(checkCenter, checkSize, 0f);
                foreach (var hit in hits)
                {
                    if (hit == null || hit.transform.IsChildOf(transform) || hit.transform == transform) continue;

                    Placeable otherPlaceable = hit.GetComponentInParent<Placeable>();
                    if (otherPlaceable == null || otherPlaceable == realPlaceable) continue;

                    Transform root = otherPlaceable.transform;
                    if (visited.Contains(root)) continue;

                    bool otherIsHoney = otherPlaceable.GetComponentInChildren<HoneyPiece>(true) != null ||
                                        hit.GetComponentInParent<HoneyPiece>() != null;

                    if (otherIsHoney || !currentIsPiston)
                    {
                        TryAttachRoot(root, visited, toCheck);
                    }
                }
            }
        }

        private void TryAttachRoot(Transform root, HashSet<Transform> visited, Queue<Transform> toCheck)
        {
            if (root == null || root == transform || visited.Contains(root)) return;

            visited.Add(root);
            attachedObjects.Add(root);
            originalParents[root] = root.parent;
            root.SetParent(transform, true);

            toCheck.Enqueue(root);
        }

        private void DetachAllObjects()
        {
            foreach (var obj in attachedObjects)
            {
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
            isMoving = false;
        }
    }

    public class PistonButtonSensor : MonoBehaviour
    {
        public PistonToggleController controller;

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (controller == null) return;
            if (other.transform.IsChildOf(controller.transform) || other.transform == controller.transform) return;

            if (other.GetComponentInParent<Character>() != null || other.attachedRigidbody != null)
            {
                controller.OnButtonPressed();
            }
        }
    }
}
