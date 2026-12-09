using UnityEngine;
using UnityEngine.SceneManagement;

public class GateOfMiniGame : Gate
{
    [SerializeField] private GameObject _miniGamePanel;

    public override void LoadScene()
    {
        _miniGamePanel.SetActive(true);
        GameState.Pause(this);
    }
}