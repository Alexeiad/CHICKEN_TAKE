using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[CustomEditor(typeof(MinigameManager))]
public class MinigameManagerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        var m = (MinigameManager)target;

        GUILayout.Space(8);

        EditorGUILayout.HelpBox(
            "≈сли в Current Level назначен пользовательский уровень, " +
            "будет отображено поле из этого уровн€. " +
            "≈сли Current Level не назначен, будет создано случайное поле " +
            "с размерами, указанными в Cell Width и Cell Height.",
            MessageType.Info
        );

        GUILayout.Space(4);

        if (GUILayout.Button("ќбновить отображение пол€", GUILayout.Height(28)))
        {
            Undo.RecordObject(m, "Update minigame field");

            m.ShowFieldFromCurrentData();

            EditorUtility.SetDirty(m);
            EditorSceneManager.MarkSceneDirty(m.gameObject.scene);
        }

        GUILayout.Space(4);

        if (GUILayout.Button("ѕересчитать подсветку"))
        {
            m.CheckCircuit();

            EditorUtility.SetDirty(m);
            EditorSceneManager.MarkSceneDirty(m.gameObject.scene);
        }
    }
}
