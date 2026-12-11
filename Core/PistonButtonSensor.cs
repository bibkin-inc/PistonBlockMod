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

            // 1. Игрок активирует любой поршень
            if (other.GetComponentInParent<Character>() != null)
            {
                controller.OnButtonPressed();
                return;
            }

            // 2. Снаряды (стрелы арбалета, шайбы, физические объекты) активируют только TriggerPiston
            if (controller.reactToProjectiles)
            {
                // Игнорируем статичные блоки и мёд, чтобы поршень не срабатывал от стен и самого себя
                if (other.GetComponentInParent<Placeable>() != null || other.GetComponentInParent<HoneyPiece>() != null)
                    return;

                // Стрелы (CrossbowArrow / Projectile), шайбы (HockeyPuck) и любые объекты с динамическим Rigidbody2D
                Rigidbody2D otherRb = other.attachedRigidbody;
                if (otherRb != null && otherRb.bodyType == RigidbodyType2D.Dynamic)
                {
                    controller.OnButtonPressed();
                }
            }
        }
    }
}
