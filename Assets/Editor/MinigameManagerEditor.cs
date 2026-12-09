using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(MinigameManager))]
public class MinigameManagerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        var m = (MinigameManager)target;
        GUILayout.Space(8);

        if (GUILayout.Button("Сгенерировать поле", GUILayout.Height(28)))
            m.Generate();

        if (GUILayout.Button("Пересчитать подсветку"))
        {
            m.CheckCircuit();
            EditorUtility.SetDirty(m);
        }
    }
}