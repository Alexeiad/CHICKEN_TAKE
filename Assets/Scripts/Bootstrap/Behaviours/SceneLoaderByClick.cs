using UnityEngine;
using UnityEngine.SceneManagement;

public class SceneLoaderByClick : MonoBehaviour
{
    [SerializeField] private int _sceneIndex = 1;

    public void Restart()
    {
        BootstrapLoader.TargetSceneIndex = SceneManager.GetActiveScene().buildIndex;
        SceneManager.LoadScene(0);
    }

    public void OnClick()
    {
        if (InformationPointView.BlocksGameplayInput) return;
        BootstrapLoader.TargetSceneIndex = _sceneIndex;
        SceneManager.LoadScene(0);
    }
}
