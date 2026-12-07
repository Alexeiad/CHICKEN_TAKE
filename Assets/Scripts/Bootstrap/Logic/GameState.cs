using System;
using System.Collections.Generic;
using UnityEngine;

public static class GameState
{
    private static readonly HashSet<object> pauseOwners = new HashSet<object>();
    private static readonly HashSet<object> cursorOwners = new HashSet<object>();
    private static readonly object legacyOwner = new object();
    private static float previousScale;
    private static CursorLockMode previousLock;
    private static bool previousVisibility;

    public static bool IsPaused => pauseOwners.Count > 0;
    public static event Action<bool> PauseChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        pauseOwners.Clear();
        cursorOwners.Clear();
        PauseChanged = null;
    }

    public static void Pause() => Pause(legacyOwner);
    public static void Resume() => Resume(legacyOwner);
    public static void TogglePause()
    {
        if (pauseOwners.Contains(legacyOwner)) Resume();
        else Pause();
    }

    public static void Pause(object owner, bool freezeTime = true, bool unlockCursor = true)
    {
        if (unlockCursor && cursorOwners.Add(owner) && cursorOwners.Count == 1)
        {
            previousLock = Cursor.lockState;
            previousVisibility = Cursor.visible;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        if (freezeTime && pauseOwners.Add(owner) && pauseOwners.Count == 1)
        {
            previousScale = Time.timeScale;
            Time.timeScale = 0f;
            PauseChanged?.Invoke(true);
        }
    }

    public static void Resume(object owner)
    {
        if (cursorOwners.Remove(owner) && cursorOwners.Count == 0)
        {
            Cursor.lockState = previousLock;
            Cursor.visible = previousVisibility;
        }
        if (pauseOwners.Remove(owner) && pauseOwners.Count == 0)
        {
            Time.timeScale = previousScale;
            PauseChanged?.Invoke(false);
        }
    }
}
