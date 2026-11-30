using UnityEditor;
using UnityEngine;

namespace Arlycad
{
    [CustomEditor(typeof(Mover))]
    public class MoverEditor : Editor
    {
        const string Help =
            "Сдвиг и поворот едут сами по себе и складываются в одну позу. " +
            "У каждого свои секунды, оси и режим: один раз, туда и обратно, бесконечно. " +
            "Дверь — поворот локально Y = 90, один раз. Лифт — сдвиг в мире по Y, туда и обратно. " +
            "Монетка — сдвиг туда и обратно, поворот в мире Y = 360, бесконечно. " +
            "Точка назначения заменяет числа обоих каналов. Зона вызывает ToEnd, ToStart или Toggle.";

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUI.BeginDisabledGroup(true);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));
            EditorGUI.EndDisabledGroup();

            EditorGUILayout.HelpBox(Help, MessageType.Info);

            Mover mover = (Mover)target;
            if (HasConcaveMesh(mover))
            {
                EditorGUILayout.HelpBox(
                    "На объекте вогнутый Mesh Collider. Пока он едет, физика пересобирает его каждый кадр и кадры проседают. " +
                    "Для двери, лифта, рычага и монетки включите Convex. " +
                    "Лестницу, арку и трубу, которые стоят на месте, не трогайте: Convex зальёт ступени и проём. " +
                    "Слишком дробный меш Unity не сделает выпуклым.",
                    MessageType.Warning);
                if (GUILayout.Button("Включить Convex"))
                    MakeConvex(mover);
            }

            EditorGUILayout.LabelField("Сдвиг", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("moveDuration"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("moveMode"));
            bool hasDestination = serializedObject.FindProperty("destination").objectReferenceValue != null;
            EditorGUI.BeginDisabledGroup(hasDestination);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("worldOffset"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("offset"));
            EditorGUI.EndDisabledGroup();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Поворот", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("turnDuration"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("turnMode"));
            EditorGUI.BeginDisabledGroup(hasDestination);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("worldAngle"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("angle"));
            EditorGUI.EndDisabledGroup();

            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("destination"));
            if (mover.destination != null && mover.destination.IsChildOf(mover.transform))
            {
                EditorGUILayout.HelpBox(
                    "Точка назначения стоит внутри этого объекта и уедет вместе с ним. Поставьте её рядом, отдельным объектом.",
                    MessageType.Warning);
            }

            SerializedProperty push = serializedObject.FindProperty("pushBodies");
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.PropertyField(push);
            bool pushChanged = EditorGUI.EndChangeCheck();

            EditorGUILayout.PropertyField(serializedObject.FindProperty("smooth"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("playOnStart"));

            bool moveForever = serializedObject.FindProperty("moveMode").enumValueIndex == (int)Mover.DriveMode.Forever;
            bool turnForever = serializedObject.FindProperty("turnMode").enumValueIndex == (int)Mover.DriveMode.Forever;
            if (!moveForever || !turnForever)
            {
                EditorGUILayout.Space();
                EditorGUILayout.PropertyField(serializedObject.FindProperty("whenStarted"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("whenFinished"));
            }

            serializedObject.ApplyModifiedProperties();
            if (pushChanged && push.boolValue)
                EnsurePusher(mover);
        }

        static void EnsurePusher(Mover mover)
        {
            Rigidbody body = mover.GetComponent<Rigidbody>();
            if (body == null)
                body = Undo.AddComponent<Rigidbody>(mover.gameObject);

            Undo.RecordObject(body, "Расталкивать тела");
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.None;
        }

        static bool HasConcaveMesh(Mover mover)
        {
            MeshCollider[] meshes = mover.GetComponentsInChildren<MeshCollider>(true);
            for (int i = 0; i < meshes.Length; i++)
            {
                if (meshes[i] != null && !meshes[i].convex)
                    return true;
            }

            return false;
        }

        static void MakeConvex(Mover mover)
        {
            MeshCollider[] meshes = mover.GetComponentsInChildren<MeshCollider>(true);
            for (int i = 0; i < meshes.Length; i++)
            {
                MeshCollider mesh = meshes[i];
                if (mesh == null || mesh.convex)
                    continue;

                Undo.RecordObject(mesh, "Включить Convex");
                mesh.convex = true;
            }
        }
    }
}
