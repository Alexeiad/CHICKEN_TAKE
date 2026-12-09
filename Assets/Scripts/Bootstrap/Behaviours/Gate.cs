using UnityEngine;
using UnityEngine.SceneManagement;

public class Gate : MonoBehaviour
{
    [SerializeField] private GameObject _targetObject;
    [SerializeField] private int _sceneIndex = 3;
    [SerializeField] private int _distance = 5;

    private bool _insideZone;

    private void Update()
    {
        if (GameState.IsPaused) return;
        if (_targetObject == null) return;

        float distance = Vector3.Distance(transform.position, _targetObject.transform.position);
        bool inside = distance < _distance;

        // Фронт: были снаружи → стали внутри
        if (inside && !_insideZone)
            OnEnterZone();

        _insideZone = inside;
    }

    /// <summary>
    /// Вызывается один раз в момент входа игрока в зону.
    /// Переопределяй в наследниках.
    /// </summary>
    protected virtual void OnEnterZone()
    {
        LoadScene();
    }

    public virtual void LoadScene()
    {
        BootstrapLoader.TargetSceneIndex = _sceneIndex;
        SceneManager.LoadScene(0);
    }
}