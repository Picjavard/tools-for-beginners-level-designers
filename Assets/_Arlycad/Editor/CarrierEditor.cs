using UnityEditor;
using UnityEngine;

namespace Arlycad
{
    [CustomEditor(typeof(Carrier))]
    public class CarrierEditor : Editor
    {
        const string Help =
            "Объём кабины, отдельный от кнопки. На платформе стоит Mover. " +
            "Куб без Rigidbody внутри становится её ребёнком и уезжает с ней. " +
            "Ящик с обычным Rigidbody не делается ребёнком: его сдвигает тот же шаг. " +
            "Игрок тоже не делается ребёнком и едет даже в прыжке. " +
            "Поле «Платформа» пустое — берётся родитель этого объёма.";

        public override void OnInspectorGUI()
        {
            EditorGUILayout.HelpBox(Help, MessageType.Info);
            DrawDefaultInspector();
        }
    }
}
