using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Wildfire.Playground
{
    internal sealed class ChannelWindow : EditorWindow
    {
        private ChannelReplay replay;
        private string source;
        private double next;
        private ChannelPreview preview;
        private bool cutaway = true;

        private void OnDisable()
        {
            preview?.Dispose();
            preview = null;
        }

        [MenuItem("Wildfire/Channel replay")]
        public static void Open() => GetWindow<ChannelWindow>("Channel replay");

        private void OnEnable()
        {
            minSize = new Vector2(440, 390);
            LoadExample();
        }

        private void LoadExample()
        {
            replay = new ChannelReplay(Example);
            source = "Synthetic example";
        }

        internal static readonly string[] Example = {
            "W85 1,True,False,True,2,0,4,6,0,0,False,True,6,255,0.75,0,True,True,0.8,-0.2,0.5",
            "W85 2,True,False,True,1,0,4,255,0.75,0,True,True,4,255,0.75,0,False,True,0.8,-0.2,0.5",
            "W85 3,True,False,False,1,0,4,255,1.25,0,True,True,4,255,1.25,0,False,True,0.8,-0.2,0.5",
            "W85 4,True,False,False,1,0,4,255,0,0,False,True,4,255,0,0,False,True,0.8,-0.2,0.5"
        };

        private void Update()
        {
            if (replay == null || !replay.Playing || EditorApplication.timeSinceStartup < next) return;
            replay.Advance();
            next = EditorApplication.timeSinceStartup + .2;
            Repaint();
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("Open trace", EditorStyles.toolbarButton)) Import();
                if (GUILayout.Button("Example", EditorStyles.toolbarButton)) LoadExample();
                cutaway = GUILayout.Toggle(cutaway, "3D cutaway", EditorStyles.toolbarButton);
                GUILayout.FlexibleSpace();
                GUILayout.Label(source, EditorStyles.miniLabel);
            }
            var f = replay.Current;
            EditorGUILayout.LabelField($"Tick {f.Tick}    ·    Wind force X {f.WindX:F2}    Z {f.WindZ:F2}", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"Lower contact {f.Low.Contact(4):P0}    ·    Upper contact {f.High.Contact(6):P0}");
            var box = GUILayoutUtility.GetRect(360, 230, GUILayout.ExpandHeight(true));
            if (cutaway)
            {
                preview ??= new ChannelPreview();
                preview.Show(box, f);
                GUILayout.Label("Near walls hidden  ·  Tree shown for scale", EditorStyles.centeredGreyMiniLabel);
            }
            else DrawSection(box, f);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Reset")) replay.Seek(0);
                if (GUILayout.Button(replay.Playing ? "Pause" : "Play"))
                {
                    if (replay.Playing) replay.Seek(replay.Index);
                    else { replay.Play(); next = EditorApplication.timeSinceStartup + .2; }
                }
                if (GUILayout.Button("Step")) replay.Seek(replay.Index + 1);
            }
            var index = EditorGUILayout.IntSlider("Sample", replay.Index + 1, 1, replay.Frames.Length);
            if (index != replay.Index + 1) replay.Seek(index - 1);
        }

        private static void DrawSection(Rect box, ChannelReplay.Frame f)
        {
            EditorGUI.DrawRect(box, new Color(.065f, .12f, .15f));
            float unit = box.height / 5;
            float x = box.center.x - unit;
            for (int z = 4; z <= 8; z++)
            {
                float y = box.yMax - (z - 3) * unit;
                var slice = z < 6 ? f.Low : f.High;
                float h = unit * slice.Contact(z);
                var color = Color.Lerp(new Color(.15f,.7f,.92f), new Color(.88f,.32f,.13f), slice.Taint);
                EditorGUI.DrawRect(new Rect(x, y + unit - h, unit * 2, h), color);
                EditorGUI.DrawRect(new Rect(x, y, unit * 2, 1), Color.gray);
                GUI.Label(new Rect(x - 45, y, 45, 20), $"z {z}", EditorStyles.whiteLabel);
                if (h > 0) GUI.Label(new Rect(x+unit*2+8, y, 130, 20), $"{slice.Taint:P0} tainted", EditorStyles.whiteLabel);
            }
            if (f.Low.Ceiling == 6)
                EditorGUI.DrawRect(new Rect(x - 5, box.yMax - 2 * unit - 2, unit * 2 + 10, 4), new Color(.92f,.72f,.46f));
        }

        private void Import()
        {
            var path = EditorUtility.OpenFilePanel("Choose W85 trace", "", "");
            if (path.Length == 0) return;
            try
            {
                replay = new ChannelReplay(File.ReadLines(path));
                source = Path.GetFileName(path);
            }
            catch (Exception error) { EditorUtility.DisplayDialog("Cannot read trace", error.Message, "OK"); }
        }
    }
}
