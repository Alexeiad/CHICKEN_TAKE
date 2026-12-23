using DG.Tweening;
using System.Linq;
using UnityEngine;
using Zenject;

public class CameraController : MonoBehaviour
{
    private IEntityRegistry<IEntity> _playerRegistry;
    private CameraSettings _settings;
    private VehicleEntity _vehicle;

    private float _yaw;
    private float _pitch;
    private Tween _distanceTween;

    private bool _initialized;
    private bool _targetAcquired;
    private Vector3 _currentOffset;
    private Vector2 _currentLimits;
    private float _currentDistance;
    private Transform _lastTarget;
    private bool _lastInVehicle;

    public Vector3 Forward =>
        Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;

    public Vector3 Right =>
        Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;

    [Inject]
    public void Construct(
        IEntityRegistry<IEntity> playerRegistry,
        CameraSettings settings,
        [InjectOptional] VehicleEntity vehicle = null)
    {
        _playerRegistry = playerRegistry;
        _settings = settings;
        _vehicle = vehicle;
    }

    private void Awake()
    {
        TryAcquireTarget();
    }

    private void OnEnable()
    {
        if (_targetAcquired)
            SubscribeGameState();
    }

    private void OnDisable()
    {
        UnsubscribeGameState();
    }

    private void LateUpdate()
    {
        if (!_targetAcquired)
        {
            if (!TryAcquireTarget())
                return;

            SubscribeGameState();
        }

        if (GameState.IsPaused || InformationPointView.BlocksGameplayInput)
            return;

        Rotation();
        View();
    }

    private void SubscribeGameState()
    {
        GameState.PauseChanged -= OnPauseChanged;
        GameState.PauseChanged += OnPauseChanged;
        OnPauseChanged(GameState.IsPaused);
    }

    private void UnsubscribeGameState()
    {
        GameState.PauseChanged -= OnPauseChanged;
    }

    private Player GetRegistryPlayer()
    {
        return _playerRegistry?.AllEntities
            .OfType<Player>()
            .FirstOrDefault(x => x != null && x.gameObject.activeInHierarchy);
    }

    private Player GetVehiclePlayer()
    {
        if (_vehicle == null)
            return null;

        Player inVehicle = _vehicle.GetComponentInChildren<Player>(includeInactive: false);
        if (inVehicle != null)
            return inVehicle;

        Transform root = _vehicle.transform.root;
        return root != null
            ? root.GetComponentsInChildren<Player>(includeInactive: false)
                .FirstOrDefault(p => p != null && p != GetRegistryPlayer())
            : null;
    }

    private Transform ResolveTargetTransform()
    {
        Player player = GetRegistryPlayer();

        if (player != null && player.State == Player.VehicleState.InVehicle)
        {
            Player vehiclePlayer = GetVehiclePlayer();
            if (vehiclePlayer != null)
                return vehiclePlayer.transform;

            if (_vehicle != null && _vehicle.gameObject.activeInHierarchy)
                return _vehicle.transform;
        }

        if (player != null)
            return player.transform;

        Player fallbackVehiclePlayer = GetVehiclePlayer();
        if (fallbackVehiclePlayer != null)
            return fallbackVehiclePlayer.transform;

        if (_vehicle != null && _vehicle.gameObject.activeInHierarchy)
            return _vehicle.transform;

        return null;
    }

    private bool IsInVehicle(Transform target)
    {
        Player player = GetRegistryPlayer();
        if (player != null)
            return player.State == Player.VehicleState.InVehicle;

        return PlayerFootstepAudio.isOnSeat || (_vehicle != null && target == _vehicle.transform);
    }

    private void SyncYawToTarget(Transform target, bool inVehicle)
    {
        Vector3 forward = GetFlatForward(target, inVehicle);
        _yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        _pitch = Mathf.Clamp(0f, _currentLimits.x, _currentLimits.y);
    }

    private void ApplyCameraPose(Transform target)
    {
        Vector3 center = target.position + _currentOffset;
        Quaternion rotation = Quaternion.Euler(_pitch, _yaw, 0f);

        transform.position = center + rotation * new Vector3(0f, 0f, -_currentDistance);
        transform.LookAt(center);
    }

    private bool TryAcquireTarget()
    {
        if (_targetAcquired)
            return true;

        if (_settings == null)
            return false;

        Transform target = ResolveTargetTransform();
        if (target == null)
            return false;

        bool inVehicle = IsInVehicle(target);

        _currentOffset = inVehicle ? _settings.Vehicle.TargetOffset : _settings.TargetOffset;
        _currentLimits = inVehicle ? _settings.Vehicle.VerticalLimits : _settings.VerticalLimits;
        _currentDistance = inVehicle ? _settings.Vehicle.Distance : _settings.Distance;
        _initialized = true;

        _lastTarget = target;
        _lastInVehicle = inVehicle;
        SyncYawToTarget(target, inVehicle);
        ApplyCameraPose(target);

        _targetAcquired = true;
        return true;
    }

    private static Vector3 GetFlatForward(Transform source, bool inVehicle)
    {
        if (source == null)
            return Vector3.forward;

        Vector3 flatForward = Vector3.ProjectOnPlane(source.forward, Vector3.up);
        if (flatForward.sqrMagnitude < 0.0001f)
            flatForward = Vector3.forward;

        return flatForward.normalized;
    }

    private void OnPauseChanged(bool paused)
    {
        if (paused)
            _distanceTween?.Pause();
        else
            _distanceTween?.Play();
    }

    private void Rotation()
    {
        Transform target = ResolveTargetTransform();
        if (target == null)
        {
            _targetAcquired = false;
            return;
        }

        bool inVehicle = IsInVehicle(target);
        if (target != _lastTarget || inVehicle != _lastInVehicle)
        {
            _lastTarget = target;
            _lastInVehicle = inVehicle;
            _initialized = false;
            SyncYawToTarget(target, inVehicle);
        }

        Vector3 targetOffset = inVehicle ? _settings.Vehicle.TargetOffset : _settings.TargetOffset;
        Vector2 targetLimits = inVehicle ? _settings.Vehicle.VerticalLimits : _settings.VerticalLimits;
        float targetDistance = inVehicle ? _settings.Vehicle.Distance : _settings.Distance;

        if (!_initialized)
        {
            _currentOffset = targetOffset;
            _currentLimits = targetLimits;
            _currentDistance = targetDistance;
            _initialized = true;
        }
        else
        {
            float speed = _settings.Vehicle.TransitionSpeed;
            float t = speed <= 0f ? 1f : 1f - Mathf.Exp(-speed * Time.deltaTime);

            _currentOffset = Vector3.Lerp(_currentOffset, targetOffset, t);
            _currentLimits = Vector2.Lerp(_currentLimits, targetLimits, t);
            _currentDistance = Mathf.Lerp(_currentDistance, targetDistance, t);
        }

        _yaw += Input.GetAxis("Mouse X") * _settings.Sensitivity;
        _pitch -= Input.GetAxis("Mouse Y") * _settings.Sensitivity;
        _pitch = Mathf.Clamp(_pitch, _currentLimits.x, _currentLimits.y);

        ApplyCameraPose(target);
    }

    private void View()
    {
        if (PlayerFootstepAudio.isOnSeat)
            return;

        if (!Input.GetKeyDown(_settings.Key))
            return;

        CameraMode targetMode =
            _settings.Mode == CameraMode.FirstPerson
                ? CameraMode.ThirdPerson
                : CameraMode.FirstPerson;

        float targetDistance =
            targetMode == CameraMode.FirstPerson
                ? _settings.MinDistance
                : _settings.MaxDistance;

        _settings.Mode = targetMode;

        _distanceTween?.Kill();

        _distanceTween = DOTween.To(
                () => _settings.Distance,
                value => _settings.Distance = value,
                targetDistance,
                0.5f)
            .SetEase(Ease.OutQuad);
    }

    private void OnDestroy()
    {
        UnsubscribeGameState();
        _distanceTween?.Kill();
    }
}