using UnityEngine;

namespace PistonBlockMod.Core
{
    public class PistonButtonSensor : MonoBehaviour
    {
        public PistonController controller;

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (controller == null || other == null) return;
            if (other.transform.IsChildOf(controller.transform) || other.transform == controller.transform) return;

            // 1. Игрок активирует любой поршень.
            if (other.GetComponentInParent<Character>() != null)
            {
                controller.OnButtonPressed();
                return;
            }

            // 2. Снаряды (стрелы арбалета, шайбы, мячи) активируют только TriggerPiston
            if (controller.reactToProjectiles)
            {
                // Игнорируем мёд и неподвижные поставленные блоки уровня
                if (other.GetComponentInParent<HoneyPiece>() != null)
                    return;

                Placeable p = other.GetComponentInParent<Placeable>();
                if (p != null && p.Placed)
                    return;

                // Стрелы арбалета, шайбы, мячи и бомбы в UCH всегда имеют Rigidbody2D
                // (включая Kinematic у летящих стрел) или не являются поставленным Placeable
                if (other.attachedRigidbody != null || other.GetComponent<Rigidbody2D>() != null)
                {
                    controller.OnButtonPressed();
                }
            }
        }
    }
}
