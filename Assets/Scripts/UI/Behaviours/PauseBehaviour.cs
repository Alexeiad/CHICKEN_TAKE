using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class PauseBehaviour : MonoBehaviour
{
    public GameObject pauseObject;
    [SerializeField] private GameObject settingsPanel;

    public bool IsPaused { get; private set; }

    private void Update()
    {
        if (InformationPointView.BlocksGameplayInput || TesterSettingsPanel.IsOpen) return;
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame) return;
#else
        if (!Input.GetKeyDown(KeyCode.Escape)) return;
#endif
        if (IsPaused && settingsPanel != null && settingsPanel.activeSelf)
            settingsPanel.SetActive(false);
        else if (IsPaused)
            Resume();
        else
            Pause();
    }

    public void Pause()
    {
        if (pauseObject == null || GameState.IsPaused ||
            InformationPointView.BlocksGameplayInput || TesterSettingsPanel.IsOpen) return;

        IsPaused = true;
        GameState.Pause(this);
        pauseObject.transform.SetAsLastSibling();
        pauseObject.SetActive(true);
    }

    public void Resume()
    {
        if (!IsPaused) return;
        IsPaused = false;
        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (pauseObject != null) pauseObject.SetActive(false);
        GameState.Resume(this);
    }

    private void OnDisable() => Resume();
}
