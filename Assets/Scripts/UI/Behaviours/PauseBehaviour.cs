using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class PauseBehaviour : MonoBehaviour
{
    public GameObject pauseObject;
    [SerializeField] private List<GameObject> pauseObjects = new List<GameObject>();

    private void Update()
    {
        if (InformationPointView.BlocksGameplayInput || TesterSettingsPanel.IsOpen) return;

#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame) return;
#else
        if (!Input.GetKeyDown(KeyCode.Escape)) return;
#endif

        if (GameState.IsPaused || (pauseObject != null && pauseObject.activeSelf))
            Resume();
        else
            Pause();
    }

    public void SetPauseObjects(IEnumerable<GameObject> objects)
    {
        pauseObjects.Clear();
        if (objects == null) return;
        foreach (var obj in objects)
        {
            if (obj != null && !pauseObjects.Contains(obj))
                pauseObjects.Add(obj);
        }
    }

    public void CloseOpenObjects()
    {
        for (int i = 0; i < pauseObjects.Count; i++)
        {
            GameObject obj = pauseObjects[i];
            if (obj != null && (obj.activeSelf || obj.activeInHierarchy))
                obj.SetActive(false);
        }
    }

    public void Pause()
    {
        if (pauseObject == null || GameState.IsPaused ||
            InformationPointView.BlocksGameplayInput || TesterSettingsPanel.IsOpen) return;

        GameState.Pause(this);
        pauseObject.transform.SetAsLastSibling();
        pauseObject.SetActive(true);
    }

    public void Resume()
    {
        CloseOpenObjects(); // ← вот это было нужно

        if (pauseObject != null && pauseObject.activeSelf)
            pauseObject.SetActive(false);

        GameState.Resume(this);
    }

    private void OnDisable() => Resume();
}