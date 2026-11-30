using UnityEditor;
using UnityEngine;

namespace Arlycad
{
    [CustomEditor(typeof(Delay))]
    public class DelayEditor : Editor
    {
        const string Help =
            "Ждёт секунды и один раз вызывает «Когда прошло». " +
            "Зона на входе зовёт Play, на выходе — Cancel: ушли раньше, дверь не откроется. " +
            "Повторный Play, пока пауза идёт, начинает отсчёт заново.";

        public override void OnInspectorGUI()
        {
            EditorGUILayout.HelpBox(Help, MessageType.Info);
            DrawDefaultInspector();

            Delay delay = (Delay)target;
            if (!Application.isPlaying)
                return;

            if (delay.IsWaiting)
                EditorGUILayout.LabelField("Идёт ожидание");
            Repaint();
        }
    }
}
