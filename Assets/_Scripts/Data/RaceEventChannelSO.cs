using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "RaceEventChannel", menuName = "Game/Events/Race Event Channel")]
public class RaceEventChannelSO : ScriptableObject
{
    public event Action OnRaceStarted;
    public event Action<IReadOnlyList<RacerState>> OnStandingsUpdated;
    public event Action<RacerState, IReadOnlyList<RacerState>> OnRaceFinished;

    public IReadOnlyList<RacerState> LastStandings { get; private set; }

    public bool HasFinished { get; private set; }

    public void ClearStandings()
    {
        LastStandings = null;
        HasFinished = false;
    }

    public void RaiseRaceStarted()
    {
        ClearStandings();
        OnRaceStarted?.Invoke();
    }

    public void RaiseStandingsUpdated(IReadOnlyList<RacerState> standings)
    {
        LastStandings = standings;
        OnStandingsUpdated?.Invoke(standings);
    }

    public void RaiseRaceFinished(RacerState winner, IReadOnlyList<RacerState> finalStandings)
    {
        HasFinished = true;
        LastStandings = finalStandings;
        OnRaceFinished?.Invoke(winner, finalStandings);
    }

    private void OnDisable() => ClearStandings();
}