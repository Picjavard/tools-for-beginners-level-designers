using System.Collections.Generic;
using UnityEngine;

namespace Arlycad
{
    /// <summary>
    /// Объём кабины. Кто внутри, едет вместе с платформой.
    /// Куб без физики становится ребёнком. Ящик с Rigidbody и игрок остаются на месте в иерархии:
    /// их сдвигает тот же шаг, что и кабину, в том числе в прыжке.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Collider))]
    [DefaultExecutionOrder(50)]
    [AddComponentMenu("Arlycad/Carrier", 5)]
    public class Carrier : MonoBehaviour
    {
        [InspectorName("Платформа")]
        [Tooltip("Кто везёт. Пусто — родитель этого объёма. На платформе обычно стоит Mover. Кнопка вызова — отдельная зона, меньше кабины.")]
        public Transform platform;

        readonly TriggerLatch latch = new TriggerLatch();
        readonly List<Passenger> passengers = new List<Passenger>();
        readonly List<GameObject> pendingRelease = new List<GameObject>();
        readonly Collider[] overlap = new Collider[32];
        readonly RaycastHit[] supportHits = new RaycastHit[8];

        Vector3 lastPosition;
        Quaternion lastRotation;
        bool hasPose;

        void Reset()
        {
            Collider col = GetComponent<Collider>();
            if (col != null)
                col.isTrigger = true;
        }

        void OnEnable()
        {
            ResolvePlatform();
            CapturePose();
        }

        void OnDisable()
        {
            for (int i = passengers.Count - 1; i >= 0; i--)
                Detach(passengers[i]);

            passengers.Clear();
            pendingRelease.Clear();
            latch.Clear();
            hasPose = false;
        }

        void Update()
        {
            if (platform == null)
                ResolvePlatform();
            if (platform == null)
                return;

            Vector3 position;
            Quaternion rotation;
            Pose(platform, out position, out rotation);
            if (!hasPose)
            {
                lastPosition = position;
                lastRotation = rotation;
                hasPose = true;
                return;
            }

            Quaternion turn = rotation * Quaternion.Inverse(lastRotation);
            bool moved = (position - lastPosition).sqrMagnitude > 0.00000001f
                || Quaternion.Angle(lastRotation, rotation) > 0.02f;
            if (moved)
            {
                for (int i = passengers.Count - 1; i >= 0; i--)
                {
                    Passenger passenger = passengers[i];
                    if (passenger.actor == null)
                    {
                        passengers.RemoveAt(i);
                        continue;
                    }

                    if (passenger.parented || passenger.body == null || passenger.body.isKinematic)
                        continue;

                    // Кинематическая плита уже толкает того, кто на ней стоит.
                    // Повторный сдвиг удваивает шаг. В воздухе контакта нет — везём сами.
                    if (CarriedByContact(passenger.body))
                        continue;

                    Vector3 target = position + turn * (passenger.body.position - lastPosition);
                    passenger.body.position = target;
                    passenger.body.rotation = turn * passenger.body.rotation;
                }

                Physics.SyncTransforms();
            }

            lastPosition = position;
            lastRotation = rotation;
        }

        void LateUpdate()
        {
            for (int i = 0; i < pendingRelease.Count; i++)
            {
                GameObject actor = pendingRelease[i];
                if (actor == null || latch.Contains(actor))
                    continue;

                if (StillInside(actor))
                {
                    latch.Enter(actor);
                    continue;
                }

                Release(actor);
            }

            pendingRelease.Clear();
        }

        void OnTriggerEnter(Collider other)
        {
            if (IgnoreCollider(other))
                return;

            ActorQuery.Hit hit = ActorQuery.Describe(other);
            if (hit.Identity == null || hit.Identity == gameObject)
                return;

            if (!latch.Enter(hit.Identity))
                return;

            if (Find(hit.Identity) != null)
                return;

            Attach(hit.Identity);
        }

        void OnTriggerExit(Collider other)
        {
            if (IgnoreCollider(other))
                return;

            ActorQuery.Hit hit = ActorQuery.Describe(other);
            if (hit.Identity == null)
                return;

            if (!latch.Exit(hit.Identity))
                return;

            pendingRelease.Add(hit.Identity);
        }

        void OnDrawGizmos()
        {
            ColliderGizmos.DrawAll(gameObject, new Color(0.75f, 0.35f, 0.9f, 1f));
        }

        void ResolvePlatform()
        {
            if (platform == null)
                platform = transform.parent != null ? transform.parent : transform;
        }

        void CapturePose()
        {
            if (platform == null)
                return;

            Pose(platform, out lastPosition, out lastRotation);
            hasPose = true;
        }

        void Attach(GameObject actor)
        {
            ResolvePlatform();
            if (platform == null)
                return;

            CharacterController controller = actor.GetComponent<CharacterController>();
            if (controller != null)
            {
                PlayerMotor motor = actor.GetComponent<PlayerMotor>();
                if (motor != null)
                    motor.SetCarrier(platform);

                passengers.Add(new Passenger(actor, null, null, false));
                return;
            }

            Rigidbody body = actor.GetComponent<Rigidbody>();
            if (body != null && !body.isKinematic)
            {
                passengers.Add(new Passenger(actor, body, null, false));
                return;
            }

            Transform previous = actor.transform.parent;
            actor.transform.SetParent(platform, true);
            passengers.Add(new Passenger(actor, body, previous, true));
        }

        void Release(GameObject actor)
        {
            for (int i = passengers.Count - 1; i >= 0; i--)
            {
                if (passengers[i].actor != actor)
                    continue;

                Detach(passengers[i]);
                passengers.RemoveAt(i);
            }
        }

        void Detach(Passenger passenger)
        {
            if (passenger.actor == null)
                return;

            PlayerMotor motor = passenger.actor.GetComponent<PlayerMotor>();
            if (motor != null)
                motor.ClearCarrier(platform);

            if (!passenger.parented)
                return;

            if (passenger.actor.transform.parent == platform)
                passenger.actor.transform.SetParent(passenger.previousParent, true);
        }

        Passenger Find(GameObject actor)
        {
            for (int i = 0; i < passengers.Count; i++)
            {
                if (passengers[i].actor == actor)
                    return passengers[i];
            }

            return null;
        }

        bool StillInside(GameObject actor)
        {
            Collider volume = GetComponent<Collider>();
            if (volume == null || actor == null)
                return false;

            BoxCollider box = volume as BoxCollider;
            Vector3 center;
            Vector3 half;
            Quaternion rotation;
            if (box != null)
            {
                Vector3 scale = box.transform.lossyScale;
                half = new Vector3(
                    Mathf.Abs(box.size.x * scale.x),
                    Mathf.Abs(box.size.y * scale.y),
                    Mathf.Abs(box.size.z * scale.z)) * 0.5f;
                center = box.transform.TransformPoint(box.center);
                rotation = box.transform.rotation;
            }
            else
            {
                Bounds bounds = volume.bounds;
                center = bounds.center;
                half = bounds.extents;
                rotation = Quaternion.identity;
            }

            int count = Physics.OverlapBoxNonAlloc(center, half, overlap, rotation, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                Collider col = overlap[i];
                if (col == null)
                    continue;

                ActorQuery.Hit hit = ActorQuery.Describe(col);
                if (hit.Identity == actor)
                    return true;
            }

            return false;
        }

        bool IgnoreCollider(Collider other)
        {
            if (other == null)
                return true;

            if (other.GetComponent<CharacterController>() != null)
                return true;

            ActorQuery.Hit hit = ActorQuery.Describe(other);
            if (hit.Identity == null)
                return true;

            if (Find(hit.Identity) != null)
                return false;

            Transform t = other.transform;
            if (t == transform || t.IsChildOf(transform) || transform.IsChildOf(t))
                return true;

            if (platform != null)
            {
                Transform identity = hit.Identity.transform;
                if (identity == platform || identity.IsChildOf(platform) || platform.IsChildOf(identity))
                    return true;
            }

            if (other.isTrigger && hit.Identity.GetComponent<CharacterController>() == null)
                return true;

            return false;
        }

        bool CarriedByContact(Rigidbody body)
        {
            if (platform == null)
                return false;

            Rigidbody floor = platform.GetComponent<Rigidbody>();
            if (floor == null || !floor.isKinematic)
                return false;

            return RestsOnPlatform(body);
        }

        bool RestsOnPlatform(Rigidbody body)
        {
            if (platform == null || body == null)
                return false;

            float reach = 0.35f;
            Collider col = body.GetComponent<Collider>();
            if (col != null)
                reach = col.bounds.extents.y + 0.15f;

            int count = Physics.RaycastNonAlloc(body.position, Vector3.down, supportHits, reach, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Transform hit = supportHits[i].transform;
                if (hit == null || hit == body.transform || hit.IsChildOf(body.transform))
                    continue;

                if (hit == platform || hit.IsChildOf(platform))
                    return true;
            }

            return false;
        }

        static void Pose(Transform support, out Vector3 position, out Quaternion rotation)
        {
            Rigidbody body = support.GetComponent<Rigidbody>();
            if (body != null && body.isKinematic)
            {
                position = body.position;
                rotation = body.rotation;
                return;
            }

            position = support.position;
            rotation = support.rotation;
        }

        sealed class Passenger
        {
            public GameObject actor;
            public Rigidbody body;
            public Transform previousParent;
            public bool parented;

            public Passenger(GameObject actor, Rigidbody body, Transform previousParent, bool parented)
            {
                this.actor = actor;
                this.body = body;
                this.previousParent = previousParent;
                this.parented = parented;
            }
        }
    }
}
