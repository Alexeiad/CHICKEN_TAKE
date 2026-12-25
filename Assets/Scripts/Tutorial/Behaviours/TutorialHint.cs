using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Zenject;

/// <summary>
/// Главный скрипт обучалок. Единственный, кто проверяет дистанцию и показывает текст.
/// Повесить один раз на сцену (например, на Canvas с подсказкой).
/// Логика: игрок в зоне ящика и стоит на месте - подсказка видна. Двигается или вышел из зоны - скрыта.
/// </summary>
public class TutorialHint : MonoBehaviour
{
    [Serializable]
    private class HintEntry
    {
        public string type;
        public string text;
    }

    [Serializable]
    private class HintsData
    {
        public List<HintEntry> hints;
    }

    [Header("UI")]
    [SerializeField] private TMP_Text _hintText;
    [Tooltip("Необязательно: панель-фон, включается/выключается вместе с текстом.")]
    [SerializeField] private GameObject _hintRoot;
    [Tooltip("Необязательно: для плавного появления/исчезновения.")]
    [SerializeField] private CanvasGroup _canvasGroup;

    [Header("Настройки")]
    [SerializeField] private float _showDistance = 10f;
    [Tooltip("Горизонтальная скорость (м/с), выше которой игрок считается двигающимся.")]
    [SerializeField] private float _moveThreshold = 0.3f;
    [Tooltip("Сколько секунд игрок должен стоять, чтобы подсказка появилась. 0.2-0.3 убирает мигание.")]
    [SerializeField] private float _standDelay = 0.25f;
    [Tooltip("Насколько другой ящик должен быть ближе, чтобы подсказка переключилась на него.")]
    [SerializeField] private float _switchMargin = 1f;
    [SerializeField] private float _fadeSpeed = 8f;

    [Header("Тексты")]
    [Tooltip("Путь к JSON в папке Resources без расширения.")]
    [SerializeField] private string _hintsJsonPath = "TutorialHints";

    private CurrentPlayer _currentPlayer;

    private static readonly List<TutorialHintView> Boxes = new List<TutorialHintView>();
    private readonly Dictionary<TutorialHintType, string> _textByType = new Dictionary<TutorialHintType, string>();

    private TutorialHintView _current;
    private Vector3 _lastPos;
    private bool _hasLastPos;
    private float _lastMoveTime;
    private float _alpha;

    public static void Register(TutorialHintView box) { if (!Boxes.Contains(box)) Boxes.Add(box); }
    public static void Unregister(TutorialHintView box) { Boxes.Remove(box); }

    [Inject]
    private void Construct(CurrentPlayer currentPlayer)
    {
        _currentPlayer = currentPlayer;
    }

    private void Awake()
    {
        RebuildLookup();
        _alpha = 0f;
        ApplyVisual();
    }

    private void RebuildLookup()
    {
        _textByType.Clear();
        var asset = Resources.Load<TextAsset>(_hintsJsonPath);
        if (asset == null)
        {
            Debug.LogError($"Tutorial hints JSON not found: Resources/{_hintsJsonPath}", this);
            return;
        }

        var data = JsonUtility.FromJson<HintsData>(asset.text);
        foreach (var entry in data.hints)
        {
            if (Enum.TryParse(entry.type, out TutorialHintType type)) _textByType[type] = entry.text;
            else Debug.LogWarning($"Unknown hint type in JSON: {entry.type}", this);
        }
    }

    private void Update()
    {
        if (_hintText == null || _currentPlayer == null) return;

        Player player = _currentPlayer.Get();

        float dt = Time.unscaledDeltaTime;
        bool wantShow = false;

        if (player == null)
        {
            _current = null;
            _hasLastPos = false;
        }
        else
        {
            Vector3 pos = player.transform.position;

            // Скорость только по горизонтали
            Vector3 delta = pos - _lastPos;
            delta.y = 0f;
            float speed = (_hasLastPos && dt > 0f) ? delta.magnitude / dt : 0f;

            _lastPos = pos;
            _hasLastPos = true;

            if (speed > _moveThreshold) _lastMoveTime = Time.unscaledTime;

            UpdateCurrent(pos);

            bool standing = Time.unscaledTime - _lastMoveTime >= _standDelay;
            wantShow = _current != null && standing;
        }

        float target = wantShow ? 1f : 0f;
        _alpha = Mathf.MoveTowards(_alpha, target, _fadeSpeed * dt);
        ApplyVisual();
    }

    private void UpdateCurrent(Vector3 p)
    {
        // Текущий ящик: вышел из зоны - сразу сбрасываем
        float curDist = float.MaxValue;
        if (_current != null)
        {
            if (!_current.isActiveAndEnabled)
            {
                _current = null;
            }
            else
            {
                curDist = Vector3.Distance(p, _current.transform.position);
                if (curDist > _showDistance) _current = null;
            }
        }

        // Ближайший ящик в зоне
        TutorialHintView nearest = null;
        float nearestDist = float.MaxValue;

        for (int i = Boxes.Count - 1; i >= 0; i--)
        {
            var box = Boxes[i];
            if (box == null)
            {
                Boxes.RemoveAt(i);
                continue;
            }
            if (!box.isActiveAndEnabled) continue;

            float d = Vector3.Distance(p, box.transform.position);
            if (d <= _showDistance && d < nearestDist)
            {
                nearest = box;
                nearestDist = d;
            }
        }

        if (_current == null)
        {
            if (nearest != null) SetCurrent(nearest);
        }
        else if (nearest != null && nearest != _current && nearestDist + _switchMargin < curDist)
        {
            SetCurrent(nearest);
        }
    }

    private void SetCurrent(TutorialHintView box)
    {
        if (!_textByType.TryGetValue(box.HintType, out var txt))
        {
            _current = null;
            return;
        }

        _current = box;
        _hintText.text = txt;
    }

    private void ApplyVisual()
    {
        bool visible = _alpha > 0.001f;

        if (_canvasGroup != null) _canvasGroup.alpha = _alpha;

        if (_hintRoot != null) { if (_hintRoot.activeSelf != visible) _hintRoot.SetActive(visible); }
        else if (_hintText != null && _hintText.gameObject.activeSelf != visible) _hintText.gameObject.SetActive(visible);
    }
}