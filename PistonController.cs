using System.Collections.Generic;
using CustomBlocks.Core;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;

namespace PistonBlockMod
{
    public class PistonController : MonoBehaviour
    
    {
        private readonly List<Transform> attachedObjects = new List<Transform>();
        private readonly Dictionary<Transform, Transform> originalParents = new Dictionary<Transform, Transform>();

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
        private bool hasAttachedThisRound = false;
        private float lastTriggerTime = -10f;

        private readonly List<BoxCollider2D> triggerColliders = new List<BoxCollider2D>();

        private bool IsPlaceableDisabled()
        {
            return realPlaceable != null && DisabledFieldRef(realPlaceable);
        }

        private void Awake()
        {
            customBlock = GetComponent<PistonBlock>();
            realPlaceable = customBlock != null ? customBlock.RealPlaceable : GetComponent<Placeable>();

            // Создаём Rigidbody2D один раз и не удаляем в рантайме, чтобы не ломать физику Placeable
            rb = GetComponent<Rigidbody2D>();
            if (rb == null)
            {
                rb = gameObject.AddComponent<Rigidbody2D>();
                rb.bodyType = RigidbodyType2D.Kinematic;
                rb.useFullKinematicContacts = false;
            }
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
            // Слой Ignore Raycast (2), чтобы триггеры не перехватывали курсор мыши и клики по UI
            int ignoreLayer = LayerMask.NameToLayer("Ignore Raycast");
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

            FixAttachedHoneySorting();
        }

        private void FixAttachedHoneySorting()
        {
            // Гарантируем, что мёд, наклеенный прямо на поршень, рисуется поверх него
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
                // Страховка: если пакет не запустил движение мгновенно (например, в оффлайне или локально), запускаем сами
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

            // Собираем склеенные блоки один раз в начале раунда и держим их до конца раунда,
            // чтобы при обратном ходе блок гарантированно возвращался вместе с поршнем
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
            if (realPlaceable == null || !realPlaceable.Placed || realPlaceable.PickedUp || realPlaceable.Placing)
                return;

            // В фазе строительства возвращаем поршень и всю связку на исходные места
            bool inPlay = IsPlayPhase();
            for (int i = 0; i < triggerColliders.Count; i++)
            {
                if (triggerColliders[i] != null && triggerColliders[i].enabled != inPlay)
                    triggerColliders[i].enabled = inPlay;
            }
            if (!IsPlayPhase())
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

        private void AttachHoneyAndGluedBlocks()
        {
            DetachAllObjects();

            Queue<Transform> toCheck = new Queue<Transform>();
            HashSet<Transform> visited = new HashSet<Transform>();

            toCheck.Enqueue(transform);
            visited.Add(transform);

            // Если мёд поставили прямо на поршень, он является дочерним HoneyPiece внутри transform.
            // Добавляем его в очередь проверки, чтобы он притянул стоящий за ним блок.
            foreach (var ownHoney in GetComponentsInChildren<HoneyPiece>(true))
            {
                if (ownHoney != null && !visited.Contains(ownHoney.transform))
                {
                    visited.Add(ownHoney.transform);
                    toCheck.Enqueue(ownHoney.transform);
                }
            }

            while (toCheck.Count > 0)
            {
                Transform current = toCheck.Dequeue();

                Bounds combinedBounds = new Bounds(current.position, Vector3.one);
                bool hasBounds = false;
                foreach (var c in current.GetComponentsInChildren<Collider2D>(true))
                {
                    if (c.isTrigger && c.GetComponentInParent<HoneyPiece>() == null) continue;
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
                Vector2 checkSize = (Vector2)combinedBounds.size + new Vector2(0.25f, 0.25f);
                Collider2D[] hits = Physics2D.OverlapBoxAll(checkCenter, checkSize, 0f);

                foreach (var hit in hits)
                {
                    if (hit == null || hit.transform.IsChildOf(transform) || hit.transform == transform) continue;

                    Placeable otherPlaceable = hit.GetComponentInParent<Placeable>();
                    if (otherPlaceable == null || otherPlaceable == realPlaceable) continue;

                    // Если наткнулись на HoneyPiece внутри другого блока, берём корневой Placeable этого блока
                    HoneyPiece hitHoney = hit.GetComponentInParent<HoneyPiece>();
                    if (hitHoney != null && hitHoney.MainBlock != null && hitHoney.MainBlock != realPlaceable)
                    {
                        otherPlaceable = hitHoney.MainBlock;
                    }

                    Transform root = otherPlaceable.transform;
                    if (visited.Contains(root)) continue;

                    bool hitIsHoney = hitHoney != null || otherPlaceable.GetComponentInChildren<HoneyPiece>(true) != null;
                    bool currentIsHoney = current.GetComponentInParent<HoneyPiece>() != null ||
                                          current.GetComponentInChildren<HoneyPiece>(true) != null;
                    bool currentIsAttachedBlock = current != transform && !currentIsHoney;

                    // Цепляем объект, если:
                    // 1) мы нашли мёд рядом с поршнем или приклеенным блоком, ИЛИ
                    // 2) текущий проверяемый объект сам является мёдом (тянет соседний блок)
                    if (hitIsHoney || currentIsHoney || currentIsAttachedBlock)
                    {
                        visited.Add(root);
                        attachedObjects.Add(root);
                        originalParents[root] = root.parent;
                        root.SetParent(transform, true);
                        toCheck.Enqueue(root);
                    }
                }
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
        }
    }
}
