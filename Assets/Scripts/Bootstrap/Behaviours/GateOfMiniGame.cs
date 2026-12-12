using UnityEngine;

public class GateOfMiniGame : Gate
{
    [SerializeField] private GameObject _miniGamePanel;

    protected override void OnEnterZone()
    {
        if (_miniGamePanel == null)
        {
            Debug.LogError("[GateOfMiniGame] _miniGamePanel не назначен", this);
            return;
        }

        _miniGamePanel.SetActive(true);
        GameState.Pause(_miniGamePanel);
    }
}