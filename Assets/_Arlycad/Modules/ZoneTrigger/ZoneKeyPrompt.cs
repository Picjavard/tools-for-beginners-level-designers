using System.Collections.Generic;
using UnityEngine;

namespace Arlycad
{
    /// <summary>
    /// Квадрат с буквой внизу экрана. Зоны сами его показывают и прячут.
    /// </summary>
    [AddComponentMenu("")]
    public class ZoneKeyPrompt : MonoBehaviour
    {
        static ZoneKeyPrompt instance;
        static readonly List<ZoneTrigger> stack = new List<ZoneTrigger>();
        GUIStyle label;

        public static void Show(ZoneTrigger zone)
        {
            if (zone == null)
                return;

            if (!stack.Contains(zone))
                stack.Add(zone);

            if (instance != null)
                return;

            GameObject host = new GameObject("Zone Key Prompt");
            host.hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSave;
            instance = host.AddComponent<ZoneKeyPrompt>();
        }

        public static void Hide(ZoneTrigger zone)
        {
            stack.Remove(zone);
        }

        void OnGUI()
        {
            for (int i = stack.Count - 1; i >= 0; i--)
            {
                if (stack[i] == null)
                    stack.RemoveAt(i);
            }

            if (stack.Count == 0)
                return;

            ZoneTrigger zone = stack[stack.Count - 1];
            string text = zone.ActivationLabel;
            if (string.IsNullOrEmpty(text))
                return;

            float size = Mathf.Round(Screen.height * 0.075f);
            float margin = Screen.height * 0.06f;
            Rect rect = new Rect((Screen.width - size) * 0.5f, Screen.height - size - margin, size, size);

            Color previous = GUI.color;
            GUI.color = new Color(0.08f, 0.08f, 0.08f, 0.9f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
            DrawBorder(rect, 3f);
            EnsureStyle(size);
            GUI.Label(rect, text, label);
            GUI.color = previous;
        }

        void EnsureStyle(float size)
        {
            if (label == null)
            {
                label = new GUIStyle(GUI.skin.label);
                label.alignment = TextAnchor.MiddleCenter;
                label.fontStyle = FontStyle.Bold;
                label.normal.textColor = Color.white;
            }

            label.fontSize = Mathf.RoundToInt(size * 0.38f);
        }

        static void DrawBorder(Rect rect, float thickness)
        {
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, thickness), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.x, rect.y, thickness, rect.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), Texture2D.whiteTexture);
        }
    }
}
