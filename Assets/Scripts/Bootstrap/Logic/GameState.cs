using System;
using System.Collections.Generic;
using UnityEngine;

public static class GameState
{
    private static readonly HashSet<object> pauseOwners = new HashSet<object>();
    private static readonly object defaultOwner = new object();
    public static bool IsPaused => pauseOwners.Count > 0;
    public static event Action<bool> PauseChanged;

    private static float previousScale = 1f;
    private static CursorLockMode previousLock;
    private static bool previousVisibility;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        pauseOwners.Clear();
        previousScale = 1f;
        previousLock = CursorLockMode.None;
        previousVisibility = true;
        PauseChanged = null;
    }

    public static void Pause() => Pause(defaultOwner);

    public static void Pause(object owner)
    {
        if (!pauseOwners.Add(owner) || pauseOwners.Count > 1) return;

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

    public static void Resume() => Resume(defaultOwner);

    public static void Resume(object owner)
    {
        if (pauseOwners.Remove(owner) && !IsPaused)
            RestoreGameplay();
    }

    private static void RestoreGameplay()
    {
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

    // Переход между сценами завершает все паузы предыдущей сцены.
    public static void ForceResume()
    {
        if (!IsPaused) return;
        pauseOwners.Clear();
        RestoreGameplay();
    }
}