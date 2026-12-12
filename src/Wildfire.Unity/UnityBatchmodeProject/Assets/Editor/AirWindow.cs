using UnityEditor;
using UnityEngine;

namespace Wildfire.Playground
{
    public sealed class AirWindow : EditorWindow
    {
        private AirScene scene = AirScene.Vent;
        private PlumeView simple, projected;
        private bool playing = true;
        private double last, remainder;

        [MenuItem("Wildfire/Air laboratory")]
        public static void Open() => GetWindow<AirWindow>("Air laboratory");

        private void OnDisable()
        {
            simple?.Dispose();
            projected?.Dispose();
            simple = projected = null;
        }

        private void Restart()
        {
            OnDisable();
            simple = new PlumeView(scene, 4);
            try { projected = new PlumeView(scene, 4); }
            catch { OnDisable(); throw; }
            last = EditorApplication.timeSinceStartup;
            remainder = 0;
        }

        private void Advance()
        {
            simple.Volume.Step(0);
            projected.Volume.Step(24);
        }

        private void Update()
        {
            if (simple == null) return;
            double now = EditorApplication.timeSinceStartup;
            if (playing) remainder += System.Math.Min(.1, now - last);
            last = now;
            if (remainder < AirVolume.StepSeconds) return;
            while (remainder >= AirVolume.StepSeconds)
            {
                Advance();
                remainder -= AirVolume.StepSeconds;
            }
            Repaint();
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var next = (AirScene)EditorGUILayout.EnumPopup(scene);
                if (GUILayout.Button("Reset") || next != scene || simple == null)
                {
                    scene = next;
                    Restart();
                }
                if (GUILayout.Button(playing ? "Pause" : "Play")) playing = !playing;
                if (GUILayout.Button("Step")) { playing = false; Advance(); }
            }
            simple.Volume.Wind = projected.Volume.Wind =
                EditorGUILayout.Slider("Wind", simple.Volume.Wind, 0, 1.6f);
            float time = simple.Volume.Tick * AirVolume.StepSeconds;
            GUILayout.Label($"{time:F2} s    •    Heat source {(time < 6 ? "on" : "off")}    •    Reset restores scene wind");
            using (new EditorGUILayout.HorizontalScope())
            {
                Draw("Buoyancy alone", simple);
                Draw("Buoyancy + pressure", projected);
            }
        }

        private static void Draw(string label, PlumeView view)
        {
            using var panel = new EditorGUILayout.VerticalScope();
            GUILayout.Label(label, EditorStyles.boldLabel);
            var rect = GUILayoutUtility.GetAspectRect((float)PlumeView.Width / PlumeView.Height);
            if (Event.current.type == EventType.Repaint)
                GUI.DrawTexture(rect, view.Draw(), ScaleMode.ScaleToFit);
        }
    }
}
