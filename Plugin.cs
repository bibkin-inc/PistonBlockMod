using System.Collections.Generic;
using BepInEx;
using CustomBlocks.Core;
using HarmonyLib;
using UnityEngine;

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
            placeable.gameObject.AddComponent(GetType());
            placeable.gameObject.AddComponent<PistonToggleController>();
            return placeable;
        }
    }

    public class PistonToggleController : MonoBehaviour
    {
        public float moveDistance = 5f;
        public float moveSpeed = 12f;
        public float cooldown = 0.4f;

        private static readonly AccessTools.FieldRef<Placeable, bool> PlacedRef =
            AccessTools.FieldRefAccess<Placeable, bool>("placed");
        private static readonly AccessTools.FieldRef<Placeable, bool> DisabledRef =
            AccessTools.FieldRefAccess<Placeable, bool>("disabled");

        private Placeable placeable;
        private Rigidbody2D rb;
        private Vector3 startPos;
        private Vector3 targetPos;
        private bool isExtended = false;
        private bool isMoving = false;
        private bool hasSavedStartPos = false;
        private float lastTriggerTime = -10f;

        private readonly List<Transform> attachedObjects = new List<Transform>();
        private readonly Dictionary<Transform, Transform> originalParents = new Dictionary<Transform, Transform>();

        private void Awake()
        {
            foreach (var p in GetComponents<Placeable>())
            {
                if (!(p is CustomBlock))
                {
                    placeable = p;
                    break;
                }
            }
            if (placeable == null) placeable = GetComponent<Placeable>();

            rb = GetComponent<Rigidbody2D>();
            if (rb == null)
            {
                rb = gameObject.AddComponent<Rigidbody2D>();
                rb.bodyType = RigidbodyType2D.Kinematic;
                rb.useFullKinematicContacts = true;
            }
        }

        private void Start()
        {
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

            PistonButtonSensor sensor = btnObj.AddComponent<PistonButtonSensor>();
            sensor.controller = this;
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

                Bounds combinedBounds = new Bounds(current.position, Vector3.one);
                bool hasBounds = false;
                foreach (var c in current.GetComponentsInChildren<Collider2D>(true))
                {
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
                    if (otherPlaceable == null || otherPlaceable == placeable) continue;

                    Transform root = otherPlaceable.transform;
                    if (visited.Contains(root)) continue;

                    string objName = otherPlaceable.name ?? "";
                    bool isHoney = objName.IndexOf("Glue", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                                   objName.IndexOf("Honey", System.StringComparison.OrdinalIgnoreCase) >= 0;

                    bool currentIsHoney = current != transform;
                    if (isHoney || currentIsHoney)
                    {
                        visited.Add(root);
                        attachedObjects.Add(root);
                        originalParents[root] = root.parent;
                        root.SetParent(transform, true);

                        Debug.Log($"[PistonBlock] Прикрепил: {root.name} (isHoney={isHoney})");

                        toCheck.Enqueue(root);
                    }
                }
            }
        }

        public void OnButtonPressed()
        {
            if (placeable == null || !PlacedRef(placeable) || DisabledRef(placeable))
                return;

            if (isMoving || Time.time - lastTriggerTime < cooldown)
                return;

            lastTriggerTime = Time.time;

            if (!hasSavedStartPos)
            {
                startPos = transform.position;
                hasSavedStartPos = true;
            }

            AttachHoneyAndGluedBlocks();

            isExtended = !isExtended;
            targetPos = isExtended
                ? startPos + (transform.up * moveDistance)
                : startPos;

            isMoving = true;
        }

        private void FixedUpdate()
        {
            if (!isMoving) return;

            if (placeable != null && DisabledRef(placeable))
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
