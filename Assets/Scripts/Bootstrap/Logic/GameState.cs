using System;
using UnityEngine;

public static class GameState
{
    public static bool IsPaused { get; private set; }
    public static event Action<bool> PauseChanged;

    private static float previousScale = 1f;
    private static CursorLockMode previousLock;
    private static bool previousVisibility;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        IsPaused = false;
        previousScale = 1f;
        previousLock = CursorLockMode.None;
        previousVisibility = true;
        PauseChanged = null;
    }

    public static void Pause()
    {
        if (IsPaused) return;
        IsPaused = true;

        // Time
        previousScale = Time.timeScale > 0f ? Time.timeScale : 1f;
        Time.timeScale = 0f;

        // Cursor
        previousLock = Cursor.lockState;
        previousVisibility = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        PauseChanged?.Invoke(true);
    }

    public static void Resume()
    {
        if (!IsPaused) return;
        IsPaused = false;

        Time.timeScale = previousScale > 0f ? previousScale : 1f;
        Cursor.lockState = previousLock;
        Cursor.visible = previousVisibility;

        PauseChanged?.Invoke(false);
    }

    public static void TogglePause()
    {
        if (IsPaused) Resume();
        else Pause();
    }

    /// <summary>
    /// Аварийное снятие паузы. Семантически = Resume, оставлен для совместимости вызовов.
    /// </summary>
    public static void ForceResume() => Resume();
}