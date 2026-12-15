using UnityEngine;

namespace Kagemichi.Sundae
{
    /// <summary>A decorative object that drops with gravity until it lands (spoon of an eliminated bot).</summary>
    public class FallingProp : MonoBehaviour
    {
        Vector3 velocity;
        bool landed;
        float spin;
        public Sfx landSound = Sfx.Clink;

        public void Launch(Vector3 initialVelocity)
        {
            velocity = initialVelocity;
            spin = Random.Range(-360f, 360f);
        }

        void Update()
        {
            if (landed) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            velocity += Physics.gravity * dt;
            Vector3 step = velocity * dt;
            if (Physics.Raycast(transform.position, step.normalized, out RaycastHit hit, step.magnitude + 0.05f, ~(1 << 2), QueryTriggerInteraction.Ignore))
            {
                transform.position = hit.point + hit.normal * 0.05f;
                transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(transform.up, hit.normal).sqrMagnitude > 0.01f
                    ? Vector3.ProjectOnPlane(transform.up, hit.normal) : Vector3.forward, hit.normal) * Quaternion.Euler(90f, 0f, 0f);
                landed = true;
                SundaeAudio.PlayAt(landSound, transform.position);
                return;
            }
            transform.position += step;
            transform.Rotate(Vector3.forward, spin * dt, Space.Self);
            if (transform.position.y < -50f) landed = true;
        }
    }
}
