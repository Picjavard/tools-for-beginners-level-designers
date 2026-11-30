using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Serialization;

namespace Arlycad
{
    /// <summary>
    /// Сдвигает и поворачивает объект. У сдвига и поворота свои секунды, оси и режим.
    /// Итоговая поза — закрытая поза плюс оба канала сразу.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Arlycad/Mover", 4)]
    public class Mover : MonoBehaviour
    {
        public enum DriveMode
        {
            [InspectorName("Один раз")]
            Once,
            [InspectorName("Туда и обратно")]
            PingPong,
            [InspectorName("Бесконечно")]
            Forever
        }

        [InspectorName("Длительность сдвига")]
        [Tooltip("Секунды одного прохода сдвига. 0 — сразу встать в конец. Для режима «Бесконечно» ноль означает стоять.")]
        [Min(0f)]
        [FormerlySerializedAs("duration")]
        public float moveDuration = 1f;

        [InspectorName("Сдвиг в мире")]
        [Tooltip("Сдвиг по осям сцены за один проход, как Force у Constant Force. Y = 1 поднимает вверх по миру. Игнорируется, если задана точка назначения.")]
        public Vector3 worldOffset;

        [InspectorName("Сдвиг локально")]
        [Tooltip("Сдвиг по осям объекта в позе «закрыто», как Relative Force. Для монетки, положенной на бок поворотом X = 90, вверх — это локальная Z.")]
        public Vector3 offset;

        [InspectorName("Режим сдвига")]
        [Tooltip("Один раз — доехать и встать. Туда и обратно — качаться. Бесконечно — ехать дальше на тот же вектор каждую длительность.")]
        public DriveMode moveMode;

        [InspectorName("Длительность поворота")]
        [Tooltip("Секунды одного прохода поворота. 0 — сразу довернуться. Для режима «Бесконечно» ноль означает не крутиться. Полный оборот — 360.")]
        [Min(0f)]
        public float turnDuration = 1f;

        [InspectorName("Поворот в мире")]
        [Tooltip("Градусы вокруг осей сцены за один проход, как Torque. Y = 360 — оборот вокруг вертикали мира.")]
        public Vector3 worldAngle;

        [InspectorName("Поворот локально")]
        [Tooltip("Градусы вокруг осей объекта за один проход, как Relative Torque. Дверь на петлях: Y = 90.")]
        public Vector3 angle;

        [InspectorName("Режим поворота")]
        [Tooltip("Один раз — довернуться и встать. Туда и обратно — качаться. Бесконечно — крутиться дальше, 360 градусов за длительность дают ровный оборот.")]
        public DriveMode turnMode;

        [InspectorName("Точка назначения")]
        [Tooltip("Пустой объект конца пути. Если задан, числа сдвига и поворота не используются: один проход — это путь до точки. Не делайте её дочерней.")]
        public Transform destination;

        [InspectorName("Расталкивать тела")]
        [Tooltip("Ехать шагом физики и сдвигать ящики с обычным Rigidbody. Нужен сплошной коллайдер, не Is Trigger. Кинематическое тело включится само.")]
        public bool pushBodies;

        [InspectorName("Плавно")]
        [Tooltip("Медленный старт и остановка у режимов «Один раз» и «Туда и обратно». Бесконечный режим всегда едет ровно.")]
        public bool smooth = true;

        [InspectorName("Ехать при старте")]
        [Tooltip("Сразу начать оба канала, когда сцена запускается.")]
        public bool playOnStart;

        [InspectorName("Когда поехал")]
        [Tooltip("Канал с концом начал проход. Бесконечный режим это событие не вызывает. Если сдвиг и поворот стартовали в одном кадре, событие одно.")]
        public UnityEvent whenStarted = new UnityEvent();

        [InspectorName("Когда приехал")]
        [Tooltip("Канал с концом доехал до края. Бесконечный режим это событие не вызывает. Если оба доехали в одном кадре, событие одно.")]
        public UnityEvent whenFinished = new UnityEvent();

        [SerializeField, HideInInspector] bool pingPong;
        [SerializeField, HideInInspector] bool turnSplit;

        Vector3 originLocalPosition;
        Quaternion originLocalRotation;
        Rigidbody body;
        float moveProgress;
        float turnProgress;
        float moveGoal;
        float turnGoal;
        float moveSign = 1f;
        float turnSign = 1f;
        bool moveMoving;
        bool turnMoving;
        bool captured;
        bool usePhysics;
        bool blocked;
        bool warnedDynamic;
        bool warnedChild;
        bool warnedTrigger;
        readonly Collider[] overlap = new Collider[24];
        readonly List<Rigidbody> pushed = new List<Rigidbody>();

        public void ToEnd()
        {
            Command(1f);
        }

        public void ToStart()
        {
            Command(0f);
        }

        public void Toggle()
        {
            bool open = moveMode != DriveMode.Forever && moveGoal > 0.5f;
            if (turnMode != DriveMode.Forever && turnGoal > 0.5f)
                open = true;
            if (moveMode == DriveMode.Forever && moveMoving && moveSign > 0f)
                open = true;
            if (turnMode == DriveMode.Forever && turnMoving && turnSign > 0f)
                open = true;

            if (open)
                ToStart();
            else
                ToEnd();
        }

        public void Stop()
        {
            moveMoving = false;
            turnMoving = false;
        }

        void OnValidate()
        {
            SplitLegacy();
        }

        void Awake()
        {
            SplitLegacy();
            Capture();
            body = GetComponent<Rigidbody>();
            if (pushBodies)
                EnsurePusher();
            else if (body != null)
                AdoptExistingBody();
        }

        void Start()
        {
            if (playOnStart)
                ToEnd();
        }

        void Update()
        {
            if (blocked || usePhysics)
                return;

            Tick(Time.deltaTime);
        }

        void FixedUpdate()
        {
            if (usePhysics && !blocked)
                Tick(Time.fixedDeltaTime);
        }

        void SplitLegacy()
        {
            if (turnSplit)
                return;

            turnDuration = moveDuration;
            if (pingPong)
            {
                moveMode = DriveMode.PingPong;
                turnMode = DriveMode.PingPong;
            }

            turnSplit = true;
        }

        void Command(float nextGoal)
        {
            bool started = false;
            Vector3 closedPosition;
            Quaternion closedRotation;
            ClosedPose(out closedPosition, out closedRotation);
            if (HasMove(closedPosition))
                Begin(ref moveMoving, ref moveGoal, ref moveSign, moveProgress, nextGoal, moveMode, ref started);
            if (HasTurn(closedRotation))
                Begin(ref turnMoving, ref turnGoal, ref turnSign, turnProgress, nextGoal, turnMode, ref started);
            if (started)
                whenStarted.Invoke();
        }

        bool HasMove(Vector3 closedPosition)
        {
            if (UseDestination())
                return (destination.position - closedPosition).sqrMagnitude > 0.00000001f;

            return worldOffset.sqrMagnitude > 0.00000001f || offset.sqrMagnitude > 0.00000001f;
        }

        bool HasTurn(Quaternion closedRotation)
        {
            if (UseDestination())
                return Quaternion.Angle(closedRotation, destination.rotation) > 0.05f;

            return worldAngle.sqrMagnitude > 0.0001f || angle.sqrMagnitude > 0.0001f;
        }

        void Begin(ref bool moving, ref float goal, ref float sign, float progress, float nextGoal, DriveMode mode, ref bool started)
        {
            if (!captured)
                Capture();

            if (mode == DriveMode.Forever)
            {
                sign = nextGoal > 0.5f ? 1f : -1f;
                if (sign < 0f)
                {
                    moving = false;
                    return;
                }

                if (!moving)
                    moving = true;
                return;
            }

            goal = nextGoal;
            if (Approximately(progress, goal))
            {
                moving = false;
                return;
            }

            if (!moving)
                started = true;
            moving = true;
        }

        void Tick(float deltaTime)
        {
            if (!moveMoving && !turnMoving)
                return;

            bool started = false;
            bool finished = false;
            TickChannel(ref moveProgress, ref moveGoal, ref moveSign, ref moveMoving, moveMode, moveDuration, deltaTime, ref started, ref finished);
            TickChannel(ref turnProgress, ref turnGoal, ref turnSign, ref turnMoving, turnMode, turnDuration, deltaTime, ref started, ref finished);
            Apply();
            if (started)
                whenStarted.Invoke();
            if (finished)
                whenFinished.Invoke();
        }

        void TickChannel(ref float progress, ref float goal, ref float sign, ref bool moving, DriveMode mode, float duration, float deltaTime, ref bool started, ref bool finished)
        {
            if (!moving)
                return;

            if (mode == DriveMode.Forever)
            {
                if (duration <= 0f)
                {
                    moving = false;
                    return;
                }

                progress += sign * deltaTime / duration;
                if (sign < 0f && progress <= 0f)
                {
                    progress = 0f;
                    moving = false;
                }

                return;
            }

            if (duration <= 0f)
            {
                progress = goal;
                moving = false;
                finished = true;
                return;
            }

            if (progress < goal)
                progress = Mathf.Min(goal, progress + deltaTime / duration);
            else
                progress = Mathf.Max(goal, progress - deltaTime / duration);

            if (!Approximately(progress, goal))
                return;

            progress = goal;
            finished = true;
            if (mode != DriveMode.PingPong)
            {
                moving = false;
                return;
            }

            goal = goal > 0.5f ? 0f : 1f;
            started = true;
        }

        void Apply()
        {
            Vector3 closedPosition;
            Quaternion closedRotation;
            ClosedPose(out closedPosition, out closedRotation);
            Vector3 position;
            Quaternion rotation;
            PoseAt(Amount(moveProgress, moveMode), Amount(turnProgress, turnMode), closedPosition, closedRotation, out position, out rotation);

            Vector3 before = usePhysics && body != null ? body.position : transform.position;
            Quaternion beforeRotation = usePhysics && body != null ? body.rotation : transform.rotation;
            ApplyWorld(position, rotation);
            if (pushBodies)
                Shove(before, beforeRotation, position, rotation);
        }

        float Amount(float progress, DriveMode mode)
        {
            if (mode == DriveMode.Forever)
                return progress;

            float t = Mathf.Clamp01(progress);
            return smooth ? Mathf.SmoothStep(0f, 1f, t) : t;
        }

        void PoseAt(float moveAmount, float turnAmount, Vector3 closedPosition, Quaternion closedRotation, out Vector3 position, out Quaternion rotation)
        {
            if (UseDestination())
            {
                Vector3 shift = destination.position - closedPosition;
                Quaternion delta = Quaternion.Inverse(closedRotation) * destination.rotation;
                position = closedPosition + shift * moveAmount;
                rotation = closedRotation * Quaternion.Euler(delta.eulerAngles * turnAmount);
                return;
            }

            if (destination != null)
                WarnChild();

            Vector3 localShift = worldOffset + closedRotation * offset;
            position = closedPosition + localShift * moveAmount;
            rotation = Quaternion.Euler(worldAngle * turnAmount) * closedRotation * Quaternion.Euler(angle * turnAmount);
        }

        void ApplyWorld(Vector3 worldPosition, Quaternion worldRotation)
        {
            if (usePhysics && body != null)
            {
                if (pushBodies)
                {
                    body.position = worldPosition;
                    body.rotation = worldRotation;
                    Physics.SyncTransforms();
                    return;
                }

                body.MovePosition(worldPosition);
                body.MoveRotation(worldRotation);
                return;
            }

            transform.SetPositionAndRotation(worldPosition, worldRotation);
        }

        void Shove(Vector3 before, Quaternion beforeRotation, Vector3 after, Quaternion afterRotation)
        {
            Quaternion turn = afterRotation * Quaternion.Inverse(beforeRotation);
            if ((after - before).sqrMagnitude < 0.00000001f && Quaternion.Angle(beforeRotation, afterRotation) < 0.05f)
                return;

            Collider[] own = GetComponentsInChildren<Collider>();
            pushed.Clear();
            for (int i = 0; i < own.Length; i++)
            {
                Collider col = own[i];
                if (col == null || !col.enabled || col.isTrigger)
                    continue;

                int count = OverlapAt(col, after, afterRotation);
                for (int h = 0; h < count; h++)
                {
                    Collider other = overlap[h];
                    if (other == null || other.isTrigger)
                        continue;
                    if (other.transform == transform || other.transform.IsChildOf(transform))
                        continue;

                    Rigidbody otherBody = other.attachedRigidbody;
                    if (otherBody == null || otherBody.isKinematic || otherBody == body)
                        continue;
                    if (pushed.Contains(otherBody))
                        continue;

                    pushed.Add(otherBody);
                    Vector3 target = after + turn * (otherBody.position - before);
                    otherBody.MovePosition(target);
                    if (Quaternion.Angle(beforeRotation, afterRotation) > 0.05f)
                        otherBody.MoveRotation(turn * otherBody.rotation);
                }
            }
        }

        int OverlapAt(Collider col, Vector3 rootPosition, Quaternion rootRotation)
        {
            Transform current = col.transform;
            Quaternion delta = rootRotation * Quaternion.Inverse(transform.rotation);
            Vector3 worldPosition = rootPosition + delta * (current.position - transform.position);
            Quaternion worldRotation = delta * current.rotation;
            Vector3 scale = Abs(current.lossyScale);

            BoxCollider box = col as BoxCollider;
            if (box != null)
            {
                Vector3 center = worldPosition + worldRotation * Vector3.Scale(box.center, scale);
                Vector3 half = Vector3.Scale(box.size, scale) * 0.5f + Vector3.one * 0.02f;
                return Physics.OverlapBoxNonAlloc(center, half, overlap, worldRotation, ~0, QueryTriggerInteraction.Ignore);
            }

            SphereCollider sphere = col as SphereCollider;
            if (sphere != null)
            {
                float radius = sphere.radius * Max(scale.x, scale.y, scale.z) + 0.02f;
                Vector3 center = worldPosition + worldRotation * Vector3.Scale(sphere.center, scale);
                return Physics.OverlapSphereNonAlloc(center, radius, overlap, ~0, QueryTriggerInteraction.Ignore);
            }

            CapsuleCollider capsule = col as CapsuleCollider;
            if (capsule != null)
            {
                float radius = capsule.radius;
                float height = capsule.height;
                if (capsule.direction == 0)
                {
                    radius *= Mathf.Max(scale.y, scale.z);
                    height *= scale.x;
                }
                else if (capsule.direction == 2)
                {
                    radius *= Mathf.Max(scale.x, scale.y);
                    height *= scale.z;
                }
                else
                {
                    radius *= Mathf.Max(scale.x, scale.z);
                    height *= scale.y;
                }

                float half = Mathf.Max(0f, height * 0.5f - radius);
                Vector3 axis = capsule.direction == 0 ? Vector3.right : capsule.direction == 2 ? Vector3.forward : Vector3.up;
                Vector3 center = worldPosition + worldRotation * Vector3.Scale(capsule.center, scale);
                Vector3 point = worldRotation * axis * half;
                return Physics.OverlapCapsuleNonAlloc(center + point, center - point, radius + 0.02f, overlap, ~0, QueryTriggerInteraction.Ignore);
            }

            Bounds bounds = col.bounds;
            return Physics.OverlapBoxNonAlloc(bounds.center, bounds.extents + Vector3.one * 0.02f, overlap, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        }

        void Capture()
        {
            originLocalPosition = transform.localPosition;
            originLocalRotation = transform.localRotation;
            captured = true;
        }

        void ClosedPose(out Vector3 position, out Quaternion rotation)
        {
            Vector3 localPosition = captured ? originLocalPosition : transform.localPosition;
            Quaternion localRotation = captured ? originLocalRotation : transform.localRotation;
            Transform parent = transform.parent;
            position = parent != null ? parent.TransformPoint(localPosition) : localPosition;
            rotation = parent != null ? parent.rotation * localRotation : localRotation;
        }

        bool UseDestination()
        {
            return destination != null && !destination.IsChildOf(transform);
        }

        void AdoptExistingBody()
        {
            if (!body.isKinematic)
            {
                blocked = true;
                if (!warnedDynamic)
                {
                    warnedDynamic = true;
                    Debug.LogWarning("Mover: у «" + name + "» Rigidbody не кинематический. Включите Is Kinematic, иначе дверь будет драться с физикой.", this);
                }

                return;
            }

            usePhysics = true;
            body.interpolation = RigidbodyInterpolation.None;
        }

        void EnsurePusher()
        {
            if (body == null)
                body = gameObject.AddComponent<Rigidbody>();

            if (!body.isKinematic && !warnedDynamic)
            {
                warnedDynamic = true;
                Debug.LogWarning("Mover: у «" + name + "» для расталкивания включён Is Kinematic.", this);
            }

            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.None;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            usePhysics = true;
            blocked = false;

            if (warnedTrigger || HasSolidCollider())
                return;

            warnedTrigger = true;
            Debug.LogWarning("Mover: у «" + name + "» нет сплошного коллайдера. Is Trigger ящики не толкает.", this);
        }

        bool HasSolidCollider()
        {
            Collider[] colliders = GetComponentsInChildren<Collider>();
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] != null && colliders[i].enabled && !colliders[i].isTrigger)
                    return true;
            }

            return false;
        }

        void WarnChild()
        {
            if (warnedChild)
                return;

            warnedChild = true;
            Debug.LogWarning("Mover: точка назначения у «" + name + "» стоит внутри него и уедет вместе с дверью. Используются сдвиг и поворот.", this);
        }

        static bool Approximately(float a, float b)
        {
            return Mathf.Abs(a - b) <= 0.0001f;
        }

        static float Max(float a, float b, float c)
        {
            return Mathf.Max(a, Mathf.Max(b, c));
        }

        static Vector3 Abs(Vector3 value)
        {
            return new Vector3(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
        }

        void OnDrawGizmosSelected()
        {
            Vector3 closedPosition;
            Quaternion closedRotation;
            ClosedPose(out closedPosition, out closedRotation);
            Vector3 endPosition;
            Quaternion endRotation;
            PoseAt(1f, 1f, closedPosition, closedRotation, out endPosition, out endRotation);

            Gizmos.color = new Color(1f, 0.55f, 0.1f);
            Gizmos.DrawLine(closedPosition, endPosition);
            Gizmos.DrawRay(endPosition, endRotation * Vector3.forward * 0.6f);
            Gizmos.color = new Color(1f, 0.75f, 0.35f);
            Gizmos.DrawRay(endPosition, endRotation * Vector3.up * 0.35f);
        }
    }
}
