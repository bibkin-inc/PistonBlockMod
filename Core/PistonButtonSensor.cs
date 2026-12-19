using System.Collections.Generic;
using UnityEngine;

namespace PistonBlockMod.Core
{
    public class PistonButtonSensor : MonoBehaviour
    {
        public PistonController controller;
        private readonly HashSet<Collider2D> overlappingActivators = new HashSet<Collider2D>();

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (controller == null || !IsActivator(other))
                return;

            if (overlappingActivators.Add(other))
                controller.OnButtonContactEntered();
        }

        private void OnTriggerExit2D(Collider2D other)
        {
            if (overlappingActivators.Remove(other) && controller != null)
                controller.OnButtonContactExited();
        }

        private void OnDisable()
        {
            ClearContacts();
        }

        private void OnDestroy()
        {
            ClearContacts();
        }

        private void ClearContacts()
        {
            if (controller != null)
            {
                foreach (Collider2D ignored in overlappingActivators)
                    controller.OnButtonContactExited();
            }
            overlappingActivators.Clear();
        }


        private bool IsHockeyProjectile(Collider2D other)
        {
            if (other.GetComponentInParent<puckSprite>() != null)
                return true;

            HockeyShooter shooter = other.GetComponentInParent<HockeyShooter>();
            if (shooter == null || shooter.impactProjectileTrigger == null)
                return false;

            Transform impactTrigger = shooter.impactProjectileTrigger.transform;
            return other.transform == impactTrigger || other.transform.IsChildOf(impactTrigger);
        }

        private bool IsActivator(Collider2D other)
        {
            if (other == null || controller == null)
                return false;
            if (other.transform == controller.transform || other.transform.IsChildOf(controller.transform))
                return false;

            // Players always activate the regular piston.
            if (other.GetComponentInParent<Character>() != null)
                return true;

            // Physical projectiles activate only the TriggerPiston variant.
            if (!controller.reactToProjectiles)
                return false;

            // UCH's hockey puck (puckSprite) moves through transform updates
            // and has no Rigidbody2D, so it needs an explicit recognition path.
            if (IsHockeyProjectile(other))
                return true;
            if (other.GetComponentInParent<HoneyPiece>() != null)
                return false;

            Placeable placeable = other.GetComponentInParent<Placeable>();
            if (placeable != null && placeable.Placed)
                return false;

            return other.attachedRigidbody != null || other.GetComponent<Rigidbody2D>() != null;
        }
    }
}
