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

            Collider2D[] hits = Physics2D.OverlapBoxAll(transform.position, new Vector2(1.3f, 1.3f), transform.eulerAngles.z);
            foreach (var hit in hits)
            {
                if (hit == null || hit.transform.IsChildOf(transform) || hit.transform == transform) continue;

                Placeable otherPlaceable = hit.GetComponentInParent<Placeable>();
                if (otherPlaceable != null && otherPlaceable != placeable)
                {
                    string objName = otherPlaceable.name ?? "";
                    if (objName.IndexOf("Glue", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                        objName.IndexOf("Honey", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        Transform glueRoot = otherPlaceable.transform;
                        if (!attachedObjects.Contains(glueRoot))
                        {
                            attachedObjects.Add(glueRoot);
                            originalParents[glueRoot] = glueRoot.parent;
                            glueRoot.SetParent(transform, true);
                        }
                    }
                }
            }
        }

        private void DetachHoneyAndGluedBlocks()
        {
            foreach (var obj in attachedObjects)
            {
                if (obj != null && originalParents.TryGetValue(obj, out Transform oldParent))
                {
                    obj.SetParent(oldParent, true);
                }
            }
            attachedObjects.Clear();
            originalParents.Clear();
        }

        private bool IsPlacedAndActive()
        {
            if (placeable == null) return false;
            return PlacedRef(placeable) && !DisabledRef(placeable) && !placeable.PickedUp && !placeable.Placing;
        }

        private bool IsPlayPhase()
        {
            if (!IsPlacedAndActive())
                return false;

            GameControl gameControl = LobbyManager.instance?.CurrentGameController;
            return gameControl != null && (gameControl.Phase == GameControl.GamePhase.PLAY || gameControl.Phase == GameControl.GamePhase.SUDDENDEATH);
        }

        public void OnButtonPressed()
        {
            if (!IsPlayPhase()) return;
            if (isMoving || (Time.time - lastTriggerTime < cooldown)) return;

            isExtended = !isExtended;
            isMoving = true;
            Vector3 direction = transform.up;
            targetPos = isExtended ? (startPos + direction * moveDistance) : startPos;
        }

        private void FixedUpdate()
        {
            if (placeable == null || !PlacedRef(placeable) || placeable.PickedUp || placeable.Placing)
            {
                if (hasSavedStartPos) DetachHoneyAndGluedBlocks();
                hasSavedStartPos = false;
                isMoving = false;
                return;
            }

            if (IsPlayPhase())
            {
                if (!hasSavedStartPos)
                {
                    startPos = transform.position;
                    targetPos = startPos;
                    isExtended = false;
                    isMoving = false;
                    hasSavedStartPos = true;
                    AttachHoneyAndGluedBlocks();
                }

                if (Vector3.Distance(transform.position, targetPos) > 0.001f)
                {
                    Vector3 nextPos = Vector3.MoveTowards(transform.position, targetPos, moveSpeed * Time.fixedDeltaTime);
                    if (rb != null)
                        rb.MovePosition(nextPos);
                    else
                        transform.position = nextPos;
                }
                else if (isMoving)
                {
                    transform.position = targetPos;
                    isMoving = false;
                    lastTriggerTime = Time.time;
                }
            }
            else if (hasSavedStartPos)
            {
                DetachHoneyAndGluedBlocks();
                transform.position = startPos;
                targetPos = startPos;
                isExtended = false;
                isMoving = false;
                hasSavedStartPos = false;
            }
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
