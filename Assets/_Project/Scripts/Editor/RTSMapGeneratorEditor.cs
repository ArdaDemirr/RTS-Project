using Emberfront.Gameplay.Map;
using UnityEditor;
using UnityEngine;

namespace Emberfront.Editor
{
    [CustomEditor(typeof(RTSMapGenerator))]
    public class RTSMapGeneratorEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            RTSMapGenerator generator = (RTSMapGenerator)target;

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("🗺️ Emberfront RTS Map Generator", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Quadrant/Halves stratejileriyle 2 oyuncu üssünü, başlangıç madenlerini ve tüm haritaya dağılan doğal kaynakları otomatik üretir.", MessageType.Info);

            EditorGUILayout.Space(8);

            // Action Buttons
            GUI.backgroundColor = new Color(0.3f, 0.9f, 0.3f);
            if (GUILayout.Button("⚡ HARİTAYI ÜRET (Generate Map)", GUILayout.Height(36)))
            {
                generator.GenerateMap();
            }

            GUI.backgroundColor = new Color(1f, 0.4f, 0.4f);
            if (GUILayout.Button("🧹 Üretilenleri Temizle (Clear Generated)", GUILayout.Height(26)))
            {
                generator.ClearGenerated();
            }
            GUI.backgroundColor = Color.white;

            EditorGUILayout.Space(8);
            if (GUILayout.Button("🎲 Yeni Rastgele Seed Belirle (Randomize Seed)"))
            {
                var seedProp = serializedObject.FindProperty("seed");
                seedProp.intValue = Random.Range(10000, 999999);
                serializedObject.ApplyModifiedProperties();
                generator.GenerateMap();
            }

            EditorGUILayout.Space(10);
            DrawDefaultInspector();
        }

        [MenuItem("Tools/Emberfront/Procedural Map Generator", false, 30)]
        public static void SelectOrSpawnGenerator()
        {
            var gen = Object.FindAnyObjectByType<RTSMapGenerator>();
            if (gen == null)
            {
                GameObject go = new GameObject("RTS_Map_Generator");
                gen = go.AddComponent<RTSMapGenerator>();
                Undo.RegisterCreatedObjectUndo(go, "Create RTS Map Generator");
            }
            Selection.activeGameObject = gen.gameObject;
        }
    }
}
