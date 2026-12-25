using System.Collections;
using FMODUnity;
using UnityEngine;
using Zenject;

public class VehicleSpawner : MonoBehaviour
{
    public enum VehicleState
    {
        OnFoot,
        InVehicle
    }

    [Header("Initial State")]
    [SerializeField] private VehicleState _initialState = VehicleState.OnFoot;

    [Header("Vehicle")]
    [SerializeField] private GameObject _vehicleObject;

    [Header("Interaction")]
    [SerializeField] private float _interactionDistance = 2f;
    [SerializeField] private KeyCode _interactionKey = KeyCode.E;

    [Header("Interaction UI")]
    [SerializeField] private PlayerInteractionZoneSO _interactionZone;

    [Header("Audio")]
    [SerializeField] private EventReference _interactionEvent;

    private Player _player;
    private Player _vehiclePlayer;
    private VehicleEntity _vehicleEntity;

    private PrometeoCarController[] _carControllers;
    private Rigidbody[] _vehicleRigidbodies;
    private WheelCollider[] _wheelColliders;

    private VehicleState _state;
    private bool _wasInZone;
    private bool _isEntering;

    [Inject]
    public void Construct(Player player)
    {
        _player = player;
    }

    private void Awake()
    {
        _state = _initialState;
    }

    private void Update()
    {
        if (GameState.IsPaused ||
            InformationPointView.BlocksGameplayInput ||
            _isEntering)
            return;

        if (_state == VehicleState.OnFoot)
        {
            UpdateInteractionZone();

            if (Input.GetKeyDown(_interactionKey) && IsPlayerNear())
                EnterVehicle();
        }
        else if (Input.GetKeyDown(_interactionKey))
        {
            ExitVehicle();
        }
    }

    // ==================== ENTER ====================

    private void EnterVehicle()
    {
        if (_player == null || _vehicleObject == null)
            return;

        _isEntering = true;

        ActivateVehicle();

        StartCoroutine(WaitForVehicleAndEnter());
    }

    private IEnumerator WaitForVehicleAndEnter()
    {
        while (!HasVehicleComponents())
        {
            FindVehicleComponents(requireActiveVehiclePlayer: true);
            yield return null;
        }

        // Выключаем пешего игрока
        _player.gameObject.SetActive(false);

        // Включаем игрока транспорта
        SetVehiclePlayerActive(true);

        // Снимаем стояночный тормоз с колёс перед поездкой
        ReleaseVehicleBrakes();

        // Включаем управление транспортом
        SetCarControllersEnabled(true);

        PlayerFootstepAudio.isOnSeat = true;
        _player.SetVehicleState(Player.VehicleState.InVehicle);

        _state = VehicleState.InVehicle;

        SetInteractionZone(false);
        PlayInteractionSound();

        _isEntering = false;
    }

    // ==================== EXIT ====================

    private void ExitVehicle()
    {
        if (_player == null)
            return;

        // Принудительно ищем компоненты заново (если _vehiclePlayer ещё не найден, возьмём активного)
        FindVehicleComponents(requireActiveVehiclePlayer: _vehiclePlayer == null);

        Vector3 exitPosition =
            _vehicleObject.transform.position +
            _vehicleObject.transform.right * _interactionDistance;

        exitPosition.y = _player.transform.position.y;

        // 1. Полностью останавливаем и отключаем управление
        SetCarControllersEnabled(false);
        StopVehicle();

        // 2. Отключаем транспортного игрока (болванку)
        SetVehiclePlayerActive(false);

        // 3. Возвращаем пешего игрока
        _player.transform.position = exitPosition;
        _player.SetVehicleState(Player.VehicleState.NotInVehicle);
        _player.gameObject.SetActive(true);
        _player.enabled = true;

        PlayerFootstepAudio.isOnSeat = false;

        // 4. Меняем состояние
        _state = VehicleState.OnFoot;

        UpdateInteractionZone();
    }

    // ==================== VEHICLE COMPONENTS ====================

    private void SetVehiclePlayerActive(bool active)
    {
        if (_vehiclePlayer == null && _vehicleObject != null)
            FindVehicleComponents(requireActiveVehiclePlayer: active);

        if (_vehiclePlayer == null)
            return;

        _vehiclePlayer.enabled = active;
        _vehiclePlayer.gameObject.SetActive(active);
    }

    private bool FindVehicleComponents(bool requireActiveVehiclePlayer = false)
    {
        if (_vehicleObject == null)
            return false;

        if (_vehicleEntity == null)
        {
            _vehicleEntity = _vehicleObject.GetComponentInChildren<VehicleEntity>(true);
        }

        if (_vehicleEntity == null)
            return false;

        // Первый раз ищем того Player в транспорте, который стал активным
        if (_vehiclePlayer == null)
        {
            Player[] players = _vehicleEntity.GetComponentsInChildren<Player>(true);

            foreach (Player candidate in players)
            {
                if (candidate != null &&
                    candidate != _player &&
                    candidate.gameObject.activeInHierarchy)
                {
                    _vehiclePlayer = candidate;
                    break;
                }
            }
        }

        // Находим все контроллеры транспорта
        if (_carControllers == null || _carControllers.Length == 0)
        {
            _carControllers = _vehicleEntity.GetComponentsInChildren<PrometeoCarController>(true);
        }

        // Находим Rigidbody транспорта
        if (_vehicleRigidbodies == null || _vehicleRigidbodies.Length == 0)
        {
            _vehicleRigidbodies = _vehicleEntity.GetComponentsInChildren<Rigidbody>(true);
        }

        // Находим WheelCollider'ы (критично для остановки)
        if (_wheelColliders == null || _wheelColliders.Length == 0)
        {
            _wheelColliders = _vehicleEntity.GetComponentsInChildren<WheelCollider>(true);
        }

        return HasVehicleComponents(requireActiveVehiclePlayer);
    }

    private bool HasVehicleComponents(bool requireActiveVehiclePlayer = false)
    {
        bool hasPlayer = requireActiveVehiclePlayer
            ? _vehiclePlayer != null && _vehiclePlayer.gameObject.activeInHierarchy
            : _vehiclePlayer != null;

        return _vehicleEntity != null &&
               hasPlayer &&
               _carControllers != null &&
               _carControllers.Length > 0;
    }

    private void SetCarControllersEnabled(bool value)
    {
        if (_carControllers == null)
            return;

        foreach (PrometeoCarController controller in _carControllers)
        {
            if (controller != null)
                controller.enabled = value;
        }
    }

    private void ReleaseVehicleBrakes()
    {
        if (_wheelColliders == null)
            return;

        foreach (WheelCollider wheel in _wheelColliders)
        {
            if (wheel != null)
                wheel.brakeTorque = 0f;
        }
    }

    private void StopVehicle()
    {
        // 1. Отключаем контроллеры
        SetCarControllersEnabled(false);

        // 2. Гасим Rigidbody
        if (_vehicleRigidbodies != null)
        {
            foreach (Rigidbody body in _vehicleRigidbodies)
            {
                if (body == null)
                    continue;

                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.Sleep();
            }
        }

        // 3. Жёстко гасим все WheelCollider'ы (самое важное для Prometeo)
        if (_wheelColliders != null)
        {
            foreach (WheelCollider wheel in _wheelColliders)
            {
                if (wheel == null)
                    continue;

                wheel.motorTorque = 0f;
                wheel.brakeTorque = 10000f;
                wheel.steerAngle = 0f;
            }
        }
        else if (_vehicleEntity != null)
        {
            // На всякий случай ищем заново
            WheelCollider[] wheels = _vehicleEntity.GetComponentsInChildren<WheelCollider>(true);
            foreach (WheelCollider wheel in wheels)
            {
                if (wheel == null)
                    continue;

                wheel.motorTorque = 0f;
                wheel.brakeTorque = 10000f;
                wheel.steerAngle = 0f;
            }
        }
    }

    // ==================== VEHICLE ACTIVATION ====================

    private void ActivateVehicle()
    {
        if (_vehicleObject.activeInHierarchy)
            return;

        Vector3 spawnPosition = transform.position;
        spawnPosition.y = _vehicleObject.transform.position.y;

        _vehicleObject.transform.SetPositionAndRotation(
            spawnPosition,
            transform.rotation);

        _vehicleObject.SetActive(true);
    }

    // ==================== INTERACTION ====================

    private bool IsPlayerNear()
    {
        if (_player == null ||
            !_player.gameObject.activeInHierarchy ||
            _vehicleObject == null)
            return false;

        Vector3 targetPosition = _vehicleObject.activeInHierarchy
            ? _vehicleObject.transform.position
            : transform.position;

        return GetHorizontalDistance(
            _player.transform.position,
            targetPosition) <= _interactionDistance;
    }

    private void UpdateInteractionZone()
    {
        if (_interactionZone == null)
            return;

        SetInteractionZone(IsPlayerNear());
    }

    private void SetInteractionZone(bool isInZone)
    {
        if (_interactionZone == null || _wasInZone == isInZone)
            return;

        _wasInZone = isInZone;
        _interactionZone.SetZoneState(isInZone);
    }

    // ==================== AUDIO ====================

    private void PlayInteractionSound()
    {
        if (_interactionEvent.IsNull)
            return;

        RuntimeManager.PlayOneShot(
            _interactionEvent,
            transform.position);
    }

    // ==================== HELPERS ====================

    private float GetHorizontalDistance(Vector3 first, Vector3 second)
    {
        first.y = 0f;
        second.y = 0f;

        return Vector3.Distance(first, second);
    }
}