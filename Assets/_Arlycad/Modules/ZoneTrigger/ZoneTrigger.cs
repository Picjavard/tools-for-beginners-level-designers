using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Arlycad
{
    /// <summary>
    /// Объём, который вызывает UnityEvent, когда в него входит подходящий объект.
    /// Сам ничего не открывает и не телепортирует: эти действия вешаются на события.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Collider))]
    [AddComponentMenu("Arlycad/Zone Trigger", 1)]
    public class ZoneTrigger : MonoBehaviour
    {
        [InspectorName("Реагировать на всех")]
        [Tooltip("Реагировать на любой физический объект. Роли тогда не проверяются.")]
        public bool reactToAny;

        [InspectorName("Роли")]
        [Tooltip("Роли-ассеты. Объект подходит, если у него или у родителя есть Role Holder с одной из этих ролей. Новая роль создаётся без кода: Create > Arlycad > Role.")]
        public List<Role> roles = new List<Role>();

        [InspectorName("Только один раз")]
        [Tooltip("После первого входа зона замолкает до перезапуска сцены или вызова ResetZone.")]
        public bool onlyOnce;

        [InspectorName("Пауза, секунды")]
        [Tooltip("Повторный вход того же объекта не раньше чем через столько секунд. Пока объект стоит внутри, зона сама не срабатывает снова.")]
        [Min(0f)]
        public float cooldown;

        [InspectorName("Повторять, пока внутри")]
        [Tooltip("Пока объект внутри, вызывать событие «Пока внутри» с паузой. Для урона и звука.")]
        public bool repeatWhileInside;

        [InspectorName("Интервал повтора")]
        [Tooltip("Пауза между повторами, в секундах.")]
        [Min(0.05f)]
        public float repeatInterval = 1f;

        [InspectorName("Ждать клавишу")]
        [Tooltip("Не вызывать «При входе» в момент входа. Пока подходящий объект внутри, внизу экрана показана клавиша. Событие входа сработает по нажатию.")]
        public bool waitForKey;

        [InspectorName("Клавиша")]
        [Tooltip("Какую клавишу показать и ждать. Буква рисуется в квадрате внизу экрана.")]
        public Key activationKey = Key.E;

        [InspectorName("Писать в консоль")]
        [Tooltip("Писать в Console, почему зона приняла или не приняла объект. Включайте, когда у студента «не работает».")]
        public bool debugLog;

        [InspectorName("При входе")]
        [Tooltip("Действия при входе. Сюда вешайте SetActive, Play, Spawn, Teleport.")]
        public UnityEvent whenEntered = new UnityEvent();

        [InspectorName("При выходе")]
        [Tooltip("Действия, когда объект вышел.")]
        public UnityEvent whenLeft = new UnityEvent();

        [InspectorName("Пока внутри")]
        [Tooltip("Повтор, пока объект внутри. Число (урон, интервал) задаётся на том компоненте, который вы вызываете, а не в этом событии.")]
        public UnityEvent whileInside = new UnityEvent();

        readonly TriggerLatch latch = new TriggerLatch();
        readonly List<GameObject> entered = new List<GameObject>();
        readonly List<GameObject> exited = new List<GameObject>();
        readonly List<GameObject> waiting = new List<GameObject>();
        readonly Dictionary<ActorId, float> nextEnterTime = new Dictionary<ActorId, float>();
        readonly Dictionary<GameObject, float> nextRepeatAt = new Dictionary<GameObject, float>();
        readonly List<GameObject> repeatKeys = new List<GameObject>();

        bool spent;
        bool keySuppressed;

        public int InsideCount
        {
            get { return latch.Count; }
        }

        void Reset()
        {
            Collider[] colliders = GetComponents<Collider>();
            for (int i = 0; i < colliders.Length; i++)
                colliders[i].isTrigger = true;
        }

        void OnTriggerEnter(Collider other)
        {
            if (IgnoreCollider(other))
                return;

            ActorQuery.Hit hit = ActorQuery.Describe(other);
            if (hit.Identity == null || hit.Identity == gameObject)
                return;

            if (!ActorQuery.Matches(hit.SearchFrom, reactToAny, roles))
            {
                Reject(hit.Identity, "нет подходящей роли");
                return;
            }

            bool first = latch.Enter(hit.Identity);
            if (!first)
                return;

            if (spent)
            {
                latch.Exit(hit.Identity);
                Reject(hit.Identity, "зона уже сработала и включено «только один раз»");
                return;
            }

            if (waitForKey)
            {
                waiting.Add(hit.Identity);
                if (!keySuppressed)
                    ZoneKeyPrompt.Show(this);
                return;
            }

            if (IsCoolingDown(hit.Identity))
            {
                latch.Exit(hit.Identity);
                Reject(hit.Identity, "ещё не прошла пауза между входами");
                return;
            }

            Stamp(hit.Identity);
            if (onlyOnce)
                spent = true;

            entered.Add(hit.Identity);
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

            waiting.Remove(hit.Identity);
            if (waitForKey && latch.Count == 0)
            {
                keySuppressed = false;
                ZoneKeyPrompt.Hide(this);
            }

            exited.Add(hit.Identity);
        }

        void Update()
        {
            if (waitForKey)
                TryActivateKey();

            if (!repeatWhileInside || nextRepeatAt.Count == 0)
                return;

            repeatKeys.Clear();
            foreach (KeyValuePair<GameObject, float> pair in nextRepeatAt)
                repeatKeys.Add(pair.Key);

            float interval = Mathf.Max(0.05f, repeatInterval);
            for (int i = 0; i < repeatKeys.Count; i++)
            {
                GameObject actor = repeatKeys[i];
                if (actor == null)
                {
                    nextRepeatAt.Remove(actor);
                    continue;
                }

                float due;
                if (!nextRepeatAt.TryGetValue(actor, out due) || Time.time < due)
                    continue;

                nextRepeatAt[actor] = Time.time + interval;
                whileInside.Invoke();
            }
        }

        /// <summary>
        /// Прячет букву, пока игрок стоит внутри. Следующий вход или ShowKey показывают её снова.
        /// </summary>
        public void HideKey()
        {
            if (!waitForKey)
                return;

            keySuppressed = true;
            ZoneKeyPrompt.Hide(this);
        }

        /// <summary>
        /// Снова показывает букву, если подходящий объект всё ещё внутри.
        /// </summary>
        public void ShowKey()
        {
            if (!waitForKey || spent)
                return;

            keySuppressed = false;
            if (latch.Count > 0)
                ZoneKeyPrompt.Show(this);
        }

        void TryActivateKey()
        {
            if (latch.Count == 0 || spent || keySuppressed)
            {
                ZoneKeyPrompt.Hide(this);
                return;
            }

            ZoneKeyPrompt.Show(this);
            if (activationKey == Key.None || Keyboard.current == null)
                return;

            KeyControl key = Keyboard.current[activationKey];
            if (key == null || !key.wasPressedThisFrame)
                return;

            bool activated = false;
            for (int i = 0; i < waiting.Count; i++)
            {
                GameObject actor = waiting[i];
                if (actor == null)
                    continue;
                if (IsCoolingDown(actor))
                {
                    Reject(actor, "ещё не прошла пауза между нажатиями");
                    continue;
                }

                Stamp(actor);
                entered.Add(actor);
                activated = true;
            }

            if (!activated)
                return;

            if (onlyOnce)
            {
                spent = true;
                ZoneKeyPrompt.Hide(this);
            }
        }

        public string ActivationLabel
        {
            get { return LabelOf(activationKey); }
        }

        static string LabelOf(Key key)
        {
            if (key == Key.None)
                return "";
            if (key == Key.Space)
                return "Space";

            string raw = key.ToString();
            if (raw.StartsWith("Digit") && raw.Length == 6)
                return raw.Substring(5);

            return raw;
        }

        void LateUpdate()
        {
            for (int i = 0; i < entered.Count; i++)
            {
                GameObject actor = entered[i];
                if (actor == null)
                    continue;

                if (debugLog)
                    Debug.Log("Зона «" + name + "»: вошёл " + actor.name, this);

                whenEntered.Invoke();

                if (repeatWhileInside)
                    nextRepeatAt[actor] = Time.time + Mathf.Max(0.05f, repeatInterval);
            }

            entered.Clear();

            for (int i = 0; i < exited.Count; i++)
            {
                GameObject actor = exited[i];
                nextRepeatAt.Remove(actor);
                if (actor == null)
                    continue;

                if (debugLog)
                    Debug.Log("Зона «" + name + "»: вышел " + actor.name, this);

                whenLeft.Invoke();
            }

            exited.Clear();
        }

        void OnDisable()
        {
            ZoneKeyPrompt.Hide(this);
            keySuppressed = false;
            latch.Clear();
            entered.Clear();
            exited.Clear();
            waiting.Clear();
            nextRepeatAt.Clear();
        }

        /// <summary>
        /// Снова разрешает вход. Уже стоящие внутри объекты сработают, только если выйдут и зайдут ещё раз.
        /// </summary>
        public void ResetZone()
        {
            spent = false;
            keySuppressed = false;
            latch.Clear();
            entered.Clear();
            exited.Clear();
            waiting.Clear();
            nextEnterTime.Clear();
            nextRepeatAt.Clear();
            ZoneKeyPrompt.Hide(this);
        }

        bool IgnoreCollider(Collider other)
        {
            if (other == null)
                return true;

            if (other.GetComponent<CharacterController>() != null)
                return true;

            Transform otherTransform = other.transform;
            if (otherTransform == transform || otherTransform.IsChildOf(transform) || transform.IsChildOf(otherTransform))
                return true;

            return false;
        }

        bool IsCoolingDown(GameObject actor)
        {
            if (cooldown <= 0f)
                return false;

            float readyAt;
            return nextEnterTime.TryGetValue(ActorId.Of(actor), out readyAt) && Time.time < readyAt;
        }

        void Stamp(GameObject actor)
        {
            if (cooldown <= 0f)
                return;

            nextEnterTime[ActorId.Of(actor)] = Time.time + cooldown;
        }

        void Reject(GameObject actor, string reason)
        {
            if (!debugLog || actor == null)
                return;

            Debug.Log("Зона «" + name + "»: " + actor.name + " — " + reason, this);
        }

        void OnDrawGizmos()
        {
            ColliderGizmos.DrawAll(gameObject, new Color(0.25f, 0.85f, 0.4f, 1f));
        }
    }
}
