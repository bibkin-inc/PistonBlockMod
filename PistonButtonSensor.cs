using UnityEngine;

namespace PistonBlockMod
{
    public class PistonButtonSensor : MonoBehaviour
    {
        public PistonController controller;

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (controller == null || other == null) return;
            if (other.transform.IsChildOf(controller.transform) || other.transform == controller.transform) return;

            if (other.GetComponentInParent<Character>() != null)
            {
                controller.OnButtonPressed();
            }
        }
    }
}
