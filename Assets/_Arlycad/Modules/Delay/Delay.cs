using UnityEngine;
using UnityEngine.Events;

namespace Arlycad
{
    /// <summary>
    /// Ждёт заданные секунды и вызывает одно событие.
    /// Зона зовёт Play, дверь висит на «Когда прошло».
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Arlycad/Delay", 6)]
    public class Delay : MonoBehaviour
    {
        [InspectorName("Секунды")]
        [Tooltip("Сколько ждать после Play. 0 вызывает событие на ближайшем кадре.")]
        [Min(0f)]
        public float seconds = 1f;

        [InspectorName("Запустить при старте")]
        [Tooltip("Начать ожидание, когда сцена запускается. Плита тогда не нужна.")]
        public bool playOnStart;

        [InspectorName("Когда прошло")]
        [Tooltip("Один раз, когда ожидание дошло до конца. Cancel до этого событие не вызывает.")]
        public UnityEvent whenFinished = new UnityEvent();

        bool waiting;
        float readyAt;

        public bool IsWaiting
        {
            get { return waiting; }
        }

        void Start()
        {
            if (playOnStart)
                Play();
        }

        void OnDisable()
        {
            waiting = false;
        }

        void Update()
        {
            if (!waiting || Time.time < readyAt)
                return;

            waiting = false;
            whenFinished.Invoke();
        }

        public void Play()
        {
            waiting = true;
            readyAt = Time.time + seconds;
        }

        public void Cancel()
        {
            waiting = false;
        }
    }
}
