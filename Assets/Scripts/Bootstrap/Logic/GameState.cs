using System;
using System.Collections.Generic;
using UnityEngine;

public static class GameState
{
    private static readonly HashSet<object> pauseOwners = new HashSet<object>();
    private static readonly HashSet<object> cursorOwners = new HashSet<object>();
    private static readonly object fallbackOwner = new object();
    private static float previousScale = 1f;
    private static CursorLockMode previousLock;
    private static bool previousVisibility;

    public static bool IsPaused => pauseOwners.Count > 0;
    public static event Action<bool> PauseChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        pauseOwners.Clear();
        cursorOwners.Clear();
        previousScale = 1f;
        PauseChanged = null;
    }

    public static void Pause() => Pause(fallbackOwner, true, true);
    public static void Resume() => Resume(fallbackOwner);

    public static void TogglePause()
    {
        if (IsPaused) ForceResume();
        else Pause(fallbackOwner, true, true);
    }

    public static void Pause(object owner, bool freezeTime = true, bool unlockCursor = true)
    {
        object targetOwner = owner ?? fallbackOwner;

        if (unlockCursor && cursorOwners.Add(targetOwner) && cursorOwners.Count == 1)
        {
            previousLock = Cursor.lockState;
            previousVisibility = Cursor.visible;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        if (freezeTime && pauseOwners.Add(targetOwner) && pauseOwners.Count == 1)
        {
            previousScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            PauseChanged?.Invoke(true);
        }
    }

    public static void Resume(object owner)
    {
        object targetOwner = owner ?? fallbackOwner;

        cursorOwners.Remove(targetOwner);
        if (cursorOwners.Count == 0)
        {
            Cursor.lockState = previousLock;
            Cursor.visible = previousVisibility;
        }

        pauseOwners.Remove(targetOwner);
        if (pauseOwners.Count == 0)
        {
            Time.timeScale = previousScale > 0f ? previousScale : 1f;
            PauseChanged?.Invoke(false);
        }
    }

    public static void ForceResume()
    {
        pauseOwners.Clear();
        cursorOwners.Clear();
        Time.timeScale = previousScale > 0f ? previousScale : 1f;
        Cursor.lockState = previousLock;
        Cursor.visible = previousVisibility;
        PauseChanged?.Invoke(false);
    }
}