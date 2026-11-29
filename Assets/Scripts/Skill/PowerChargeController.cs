using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[DisallowMultipleComponent]
public class PowerChargeController : MonoBehaviour
{
    [SerializeField, Min(0.05f)] private float chargeSeconds = 1.2f;
    [SerializeField, Range(0f, 1f)] private float minimumFirePower = 0.1f;
    private const float ChargeSoundGain = .45f;

    private TurnCharacterController turnCharacter;
    private AimController aimController;
    private CharacterVisual characterVisual;
    private TurnManager turnManager;
    private bool isCharging;
    private bool hasReleasedPower;
    private bool suppressReleaseFireUntilSpaceUp;
    private float currentPower;
    private float releasedPower;
    private AudioSource chargeAudio;

    public bool IsCharging => isCharging;
    public float CurrentPower => currentPower;

    private void Awake()
    {
        ObjectHeadBalanceTable balance = ObjectHeadBalanceTable.Load();
        if (balance != null)
        {
            chargeSeconds = Mathf.Max(0.05f, balance.GetFloat("charge.duration_seconds", chargeSeconds));
            minimumFirePower = Mathf.Clamp01(balance.GetFloat("charge.minimum_power", minimumFirePower));
        }

        turnCharacter = GetComponent<TurnCharacterController>();
        aimController = GetComponent<AimController>();
        characterVisual = GetComponent<CharacterVisual>();
        turnManager = FindTurnManager();
    }

    private void OnDisable()
    {
        ResetCharge();
        hasReleasedPower = false;
        suppressReleaseFireUntilSpaceUp = false;
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused && isCharging)
            CancelChargeFromInput();
    }

    private void Update()
    {
        if (!Application.isFocused || Time.timeScale <= 0f)
        {
            if (isCharging) CancelChargeFromInput();
            else CancelCharge();
            return;
        }
        if (turnManager == null)
        {
            turnManager = FindTurnManager();
        }

        if (turnCharacter == null ||
            !turnCharacter.AcceptsLocalInput ||
            turnManager == null ||
            !turnManager.CanCharacterFire(turnCharacter))
        {
            ResetCharge();
            return;
        }

        ReadChargeInput(out bool pressed, out bool held, out bool released);

        if (suppressReleaseFireUntilSpaceUp)
        {
            if (!held)
            {
                suppressReleaseFireUntilSpaceUp = false;
            }

            ResetCharge();
            return;
        }

        if (isCharging &&
            turnManager.CurrentPhase == TurnPhase.Aiming &&
            WasCancelPressed())
        {
            CancelChargeFromInput();
            return;
        }

        if (pressed && !isCharging)
            BeginCharge();

        if (isCharging && held)
        {
            currentPower = Mathf.Clamp01(currentPower + Time.deltaTime / chargeSeconds);
            aimController?.SetChargePower(currentPower);
            if (chargeAudio != null)
                ObjectHeadAudio.ApplySfxMix(chargeAudio, ChargeSoundGain * ObjectHeadAudio.SfxVolume);
        }

        if (isCharging && released)
        {
            ReleasePower(Mathf.Max(currentPower, minimumFirePower));
        }
        else if (isCharging && !held)
        {
            // A disconnected controller may leave no button-up event.
            CancelCharge();
        }
    }

    private void BeginCharge()
    {
        isCharging = true;
        currentPower = 0f;
        if (chargeAudio == null)
        {
            var library = Resources.Load<ObjectHeadAudioLibrary>("ObjectHeadAudioLibrary");
            if (library == null || library.chargeSound == null) return;
            chargeAudio = gameObject.AddComponent<AudioSource>();
            chargeAudio.playOnAwake = false;
            chargeAudio.loop = true;
            chargeAudio.spatialBlend = 0f;
            chargeAudio.clip = library.chargeSound;
        }
        ObjectHeadAudio.ApplySfxMix(chargeAudio, ChargeSoundGain * ObjectHeadAudio.SfxVolume);
        chargeAudio.Play();
    }

    private TurnManager FindTurnManager()
    {
#if UNITY_6000_0_OR_NEWER || UNITY_2023_1_OR_NEWER
        return Object.FindAnyObjectByType<TurnManager>();
#else
        return Object.FindObjectOfType<TurnManager>();
#endif
    }

    public bool ConsumeReleasedPower(out float power)
    {
        power = releasedPower;

        if (!hasReleasedPower)
        {
            return false;
        }

        hasReleasedPower = false;
        releasedPower = 0f;
        return true;
    }

    public void CancelCharge()
    {
        hasReleasedPower = false;
        releasedPower = 0f;
        ResetCharge();
    }

    private void CancelChargeFromInput()
    {
        CancelCharge();
        suppressReleaseFireUntilSpaceUp = true;
        characterVisual?.RestoreAfterChargeCancel();
    }

    private void ReleasePower(float power)
    {
        releasedPower = Mathf.Clamp01(power);
        hasReleasedPower = true;
        ResetCharge();
    }

    private void ResetCharge()
    {
        if (isCharging && chargeAudio != null)
            chargeAudio.Stop();
        isCharging = false;
        currentPower = 0f;
        aimController?.SetChargePower(0f);
    }

    private void ReadChargeInput(out bool pressed, out bool held, out bool released)
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        pressed = (keyboard != null && keyboard.spaceKey.wasPressedThisFrame) ||
                  ObjectHeadGamepadInput.WasChargePressed();
        held = (keyboard != null && keyboard.spaceKey.isPressed) ||
               ObjectHeadGamepadInput.IsChargeHeld();
        released = (keyboard != null && keyboard.spaceKey.wasReleasedThisFrame) ||
                   ObjectHeadGamepadInput.WasChargeReleased();
#else
        pressed = Input.GetKeyDown(KeyCode.Space);
        held = Input.GetKey(KeyCode.Space);
        released = Input.GetKeyUp(KeyCode.Space);
#endif
    }

    private static bool WasCancelPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        return (keyboard != null && keyboard.cKey.wasPressedThisFrame) ||
               ObjectHeadGamepadInput.WasCancelPressed();
#else
        return Input.GetKeyDown(KeyCode.C);
#endif
    }
}
