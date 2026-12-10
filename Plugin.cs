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
        public override Rect SpriteRect => new Rect(0, 0, 64, 64);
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
        private bool hasSavedStartPos = false;
        private float lastTriggerTime = -10f;

        private void Awake()
        {
            placeable = GetComponent<Placeable>();
            rb = GetComponent<Rigidbody2D>();
            if (rb == null)
            {
                rb = gameObject.AddComponent<Rigidbody2D>();
                rb.bodyType = RigidbodyType2D.Kinematic;
            }
        }

        private void Start()
        {
            Vector2 blockSize = Vector2.one;
            BoxCollider2D mainCol = GetComponent<BoxCollider2D>();
            if (mainCol != null)
            {
                blockSize = mainCol.size;
            }

            float halfX = blockSize.x * 0.5f;
            float halfY = blockSize.y * 0.5f;

            CreateButtonTrigger("LeftButton", new Vector2(-halfX - 0.1f, 0f), new Vector2(0.2f, blockSize.y * 0.8f));
            CreateButtonTrigger("RightButton", new Vector2(halfX + 0.1f, 0f), new Vector2(0.2f, blockSize.y * 0.8f));
            CreateButtonTrigger("BottomButton", new Vector2(0f, -halfY - 0.1f), new Vector2(blockSize.x * 0.8f, 0.2f));
        }

        private void CreateButtonTrigger(string name, Vector2 offset, Vector2 size)
        {
            GameObject btnObj = new GameObject(name);
            btnObj.transform.SetParent(transform);
            btnObj.transform.localPosition = offset;
            btnObj.transform.localRotation = Quaternion.identity;

            BoxCollider2D col = btnObj.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = size;

            PistonButtonSensor sensor = btnObj.AddComponent<PistonButtonSensor>();
            sensor.controller = this;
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
            if (Time.time - lastTriggerTime < cooldown) return;

            lastTriggerTime = Time.time;
            isExtended = !isExtended;
            Vector3 direction = transform.up;
            targetPos = isExtended ? (startPos + direction * moveDistance) : startPos;
        }

        private void FixedUpdate()
        {
            if (placeable == null || !PlacedRef(placeable) || placeable.PickedUp || placeable.Placing)
            {
                hasSavedStartPos = false;
                return;
            }

            if (IsPlayPhase())
            {
                if (!hasSavedStartPos)
                {
                    startPos = transform.position;
                    targetPos = startPos;
                    isExtended = false;
                    hasSavedStartPos = true;
                }

                if (Vector3.Distance(transform.position, targetPos) > 0.001f)
                {
                    Vector3 nextPos = Vector3.MoveTowards(transform.position, targetPos, moveSpeed * Time.fixedDeltaTime);
                    if (rb != null)
                        rb.MovePosition(nextPos);
                    else
                        transform.position = nextPos;
                }
            }
            else if (hasSavedStartPos)
            {
                transform.position = startPos;
                targetPos = startPos;
                isExtended = false;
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
