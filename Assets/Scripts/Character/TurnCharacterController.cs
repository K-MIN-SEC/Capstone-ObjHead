using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(Collider2D))]
public class TurnCharacterController : MonoBehaviour
{
    private const float ExternalMotionGroundedYThreshold = 0.05f;
    private static PhysicsMaterial2D noFrictionMaterial;

    [Header("Movement")]
    [SerializeField] private float moveSpeed = 5f;
    [SerializeField] private float jumpForce = 8f;

    [Header("Gravity")]
    [SerializeField] private float customGravity = 25f;
    [SerializeField] private float minJumpVelocityMultiplier = 0.5f;
    [SerializeField] private float heldJumpGravityMultiplier = 0.4f;
    [SerializeField] private float gravityReturnDuration = 0.37f;
    [SerializeField] private float fallGravityIncreasePerSecond = 0.25f;
    [SerializeField] private float maxGravityMultiplier = 2f;
    [SerializeField] private float maxFallSpeed = 18f;

    [Header("Ground Check")]
    [SerializeField] private float groundCheckDistance = 0.08f;
    [SerializeField] private LayerMask groundLayer = ~0;

    [Header("Jet Jump")]
    [SerializeField, Min(0.02f)] private float jetJumpGroundedStabilitySeconds = 0.12f;
    [SerializeField, Range(5f, 8f)] private float maxFallDamageImmunitySeconds = 6f;

    private readonly RaycastHit2D[] groundHits = new RaycastHit2D[4];
    private Rigidbody2D body;
    private Collider2D bodyCollider;
    private CharacterVisual characterVisual;
    private PowerChargeController powerChargeController;
    private float horizontalInput;
    private bool jumpRequested;
    private bool jumpHeld;
    private bool jumpReleased;
    private readonly ObjectHeadJumpWindow jumpWindow = new ObjectHeadJumpWindow();
    private bool isJumping;
    private bool isGrounded;
    private bool hasControl;
    private float externalMotionTimer;
    private float fallGravityTimer;
    private float timedMoveSpeedMultiplier = 1f;
    private float timedMoveSpeedMultiplierTimer;
    private float hazardMoveSpeedMultiplier = 1f;
    private bool ignoreFallDamageUntilGrounded;
    private bool leftGroundDuringImmunity;
    private float fallDamageImmunityRemaining;
    private float groundedStabilityTimer;
    private float noFrictionTimer;
    private TerrainManager surfaceTerrain;
    public bool IsOnIce {get;private set;}
    public const float IceAcceleration=6f,IceBraking=1.5f;
    private PhysicsMaterial2D originalColliderMaterial;
    private ObjectHeadVacuumDefinition hoverTuning;
    private float hoverRemaining,hoverClearance,hoverTargetY,hoverMinimumY;
    public bool IsVacuumHovering => hoverRemaining>0;
    public void BeginVacuumHover(float charge,ObjectHeadVacuumDefinition tuning)
    {
        if(tuning==null || !ObjectHeadCommonAuthority.CanWrite)return;
        jumpWindow.Reset();
        hoverTuning=tuning;hoverRemaining=tuning.hoverSeconds;
        hoverClearance=Mathf.Lerp(tuning.hoverHeight.x,tuning.hoverHeight.y,Mathf.Clamp01(charge));
        hoverTargetY=hoverMinimumY=body.position.y+hoverClearance;
        BeginJetJumpFallDamageImmunity();body.linearVelocity=Vector2.zero;
    }

    private bool TickVacuumHover()
    {
        if(!IsVacuumHovering)return false;
        if(!hasControl || hoverTuning==null){hoverRemaining=0;BeginJetJumpFallDamageImmunity();return false;}
        hoverRemaining=Mathf.Max(0,hoverRemaining-Time.fixedDeltaTime);
        var terrain=FindAnyObjectByType<TerrainManager>();
        // Only follow solid terrain below; never jump through a roof or teleport onto a ledge.
        var foot=new Vector2(bodyCollider.bounds.center.x,bodyCollider.bounds.min.y+.03f);
        if(terrain!=null && terrain.TryCheckTerrainHit(foot,foot+Vector2.down*hoverTuning.groundProbe,out var floor))
            hoverTargetY=Mathf.Max(hoverMinimumY,floor.point.y+bodyCollider.bounds.extents.y+hoverClearance);
        var velocity=body.linearVelocity;
        velocity.x=horizontalInput*moveSpeed*Mathf.Min(timedMoveSpeedMultiplier,hazardMoveSpeedMultiplier)*(GetComponent<ObjectHeadLiquorStatus>()?.MovementMultiplier??1f);
        velocity.y=Mathf.Clamp((hoverTargetY-body.position.y)*4,-hoverTuning.verticalSpeed,hoverTuning.verticalSpeed);
        body.linearVelocity=velocity;isGrounded=false;jumpRequested=false;jumpReleased=false;
        if(hoverRemaining<=0)BeginJetJumpFallDamageImmunity();
        return true;
    }

    public bool HasControl => hasControl;
    private TurnManager inputAuthority;
    public bool AcceptsLocalInput
    {
        get
        {
            if (!hasControl || UseNetworkInput) return false;
            if (inputAuthority == null) inputAuthority = FindAnyObjectByType<TurnManager>();
            return inputAuthority != null && inputAuthority.CanLocalUserControl(this);
        }
    }
    public bool UseNetworkInput {get;set;}
    // Replicas read their owner's controls, but never solve movement or gravity locally.
    public bool UsesAuthoritativeMotion { get; private set; }
    public void ConfigureAuthoritativeMotion()
    {
        UsesAuthoritativeMotion = true;
        body.bodyType = RigidbodyType2D.Kinematic;
        body.linearVelocity = Vector2.zero;
    }
    public void ApplyNetworkGrounded(bool grounded) { isGrounded = grounded; }
    public float InputMoveX => horizontalInput;
    public bool InputJumpHeld => jumpHeld;
    private bool unsentJumpPress;
    public bool ConsumeJumpPress()
    {
        bool pressed = unsentJumpPress;
        unsentJumpPress = false;
        return pressed;
    }
    private float networkInputUntil;
    public void SetNetworkInput(float move,bool held,bool pressed=false)
    {
        if(!UseNetworkInput || !hasControl)return;
        horizontalInput=Mathf.Clamp(move,-1,1);
        if(pressed || (held && !jumpHeld))jumpRequested=true;
        if(!held && (jumpHeld || pressed))jumpReleased=true;
        jumpHeld=held;networkInputUntil=Time.unscaledTime+.35f;
        UpdateFacingFromMovement();
    }
    public bool IsGrounded => isGrounded;
    public float NavigationMoveSpeed => moveSpeed;
    public float NavigationJumpSpeed => jumpForce;
    public float NavigationGravity => customGravity;
    public float NavigationExternalGravity(float elapsed) => customGravity * (elapsed<gravityReturnDuration && gravityReturnDuration>0 ?
        Mathf.Lerp(heldJumpGravityMultiplier,1f,elapsed/gravityReturnDuration) :
        Mathf.Min(1f+Mathf.Max(0,elapsed-gravityReturnDuration)*fallGravityIncreasePerSecond,maxGravityMultiplier));
    public float NavigationMaxFallSpeed => maxFallSpeed;
    public float NavigationHeldGravity => customGravity * heldJumpGravityMultiplier;
    public bool IsTurnAvailable => isActiveAndEnabled && gameObject.activeInHierarchy;
    public bool IgnoreFallDamageUntilGrounded => ignoreFallDamageUntilGrounded;

    public void ConfigureMovement(float horizontalSpeed, float verticalJumpForce)
    {
        moveSpeed = Mathf.Max(0.1f, horizontalSpeed);
        jumpForce = Mathf.Max(0.1f, verticalJumpForce);
    }

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<Collider2D>();
        characterVisual = GetComponent<CharacterVisual>();
        powerChargeController = GetComponent<PowerChargeController>();
        body.gravityScale = 0f;
        originalColliderMaterial = bodyCollider != null ? bodyCollider.sharedMaterial : null;
    }

    private void OnDisable()
    {
        hoverRemaining=0;
        hasControl = false;
        ResetInput();
        ClearHazardSlow();
        ClearFallDamageImmunity();
        RestoreColliderFriction();
    }

    private void Update()
    {
        if(UseNetworkInput)
        {
            if(!hasControl || Time.unscaledTime>networkInputUntil)ResetInput();
            return;
        }
        if (!AcceptsLocalInput || !Application.isFocused || Time.timeScale <= 0f)
        {
            ResetInput();
            return;
        }

#if ENABLE_INPUT_SYSTEM
        ReadInputSystemKeyboard();
#else
        ReadLegacyKeyboard();
#endif
    }

    private void FixedUpdate()
    {
        if (UsesAuthoritativeMotion) return;
        if(ObjectHeadCaptivity.Captured(this))
        { body.linearVelocity=Vector2.zero;body.angularVelocity=0;ResetInput();return; }
        if(TickVacuumHover())return;
        isGrounded = CheckGrounded();
        UpdateFallDamageImmunity();
        UpdateNoFrictionTimer();
        UpdateIceSurface();
        Vector2 velocity = body.linearVelocity;
        bool preserveExternalMotion = ShouldPreserveExternalMotion(velocity);
        bool canUseInput = hasControl && !preserveExternalMotion;
        UpdateTemporaryMoveSpeedMultiplier();

        if (!preserveExternalMotion)
        {
            if (canUseInput)
            {
                float multiplier = Mathf.Min(timedMoveSpeedMultiplier, hazardMoveSpeedMultiplier);
                float target=horizontalInput * moveSpeed * multiplier * (GetComponent<ObjectHeadLiquorStatus>()?.MovementMultiplier??1f);
                velocity.x=IsOnIce?Mathf.MoveTowards(velocity.x,target,(Mathf.Abs(horizontalInput)>.01f?IceAcceleration:IceBraking)*Time.fixedDeltaTime):target;
            }
            else if (isGrounded)
            {
                velocity.x = IsOnIce?Mathf.MoveTowards(velocity.x,0,IceBraking*Time.fixedDeltaTime):0f;
            }
        }

        externalMotionTimer = Mathf.Max(0f, externalMotionTimer - Time.fixedDeltaTime);
        if (isGrounded && velocity.y <= 0f)
        {
            isJumping = false;
            fallGravityTimer = 0f;
        }

        if (jumpWindow.Tick(Time.time, isGrounded && velocity.y <= 0.05f, canUseInput, jumpRequested))
        {
            // A tap buffered before landing remains a short jump after the key is released.
            velocity.y = jumpForce * (jumpHeld ? 1f : minJumpVelocityMultiplier);
            isJumping = true;
            fallGravityTimer = 0f;
        }

        if (jumpReleased && isJumping && velocity.y > jumpForce * minJumpVelocityMultiplier)
        {
            velocity.y = jumpForce * minJumpVelocityMultiplier;
        }

        bool useHeldJumpGravity = isJumping && jumpHeld && velocity.y > 0f;
        if (isGrounded && velocity.y < 0f)
        {
            velocity.y = 0f;
        }
        else if (!isGrounded || velocity.y > 0f)
        {
            float gravityMultiplier = useHeldJumpGravity ? heldJumpGravityMultiplier : GetFallingGravityMultiplier();
            velocity.y = Mathf.Max(velocity.y - customGravity * gravityMultiplier * Time.fixedDeltaTime, -maxFallSpeed);
            if (!useHeldJumpGravity)
            {
                fallGravityTimer += Time.fixedDeltaTime;
            }
        }

        body.linearVelocity = velocity;
        jumpRequested = false;
        jumpReleased = false;
    }

    public void SetControlEnabled(bool enabled)
    {
        hasControl = enabled && IsTurnAvailable;
        if (!hasControl)
        {
            ResetInput();
        }
    }

    public void PreserveExternalMotion(float seconds)
    {
        externalMotionTimer = Mathf.Max(externalMotionTimer, seconds);
        ResetInput();
    }

    public void SuppressGroundFriction(float seconds)
    {
        if (bodyCollider == null || seconds <= 0f)
        {
            return;
        }

        if (noFrictionTimer <= 0f && bodyCollider.sharedMaterial != noFrictionMaterial)
        {
            originalColliderMaterial = bodyCollider.sharedMaterial;
        }

        noFrictionTimer = Mathf.Max(noFrictionTimer, seconds);
        bodyCollider.sharedMaterial = GetNoFrictionMaterial();
    }

    public void BeginJetJumpFallDamageImmunity()
    {
        ignoreFallDamageUntilGrounded = true;
        leftGroundDuringImmunity = !isGrounded;
        fallDamageImmunityRemaining = Mathf.Clamp(maxFallDamageImmunitySeconds, 5f, 8f);
        groundedStabilityTimer = 0f;
    }

    public void ClearFallDamageImmunity()
    {
        ignoreFallDamageUntilGrounded = false;
        leftGroundDuringImmunity = false;
        fallDamageImmunityRemaining = 0f;
        groundedStabilityTimer = 0f;
    }

    public void ApplyMoveSpeedMultiplier(float multiplier, float seconds)
    {
        timedMoveSpeedMultiplier = Mathf.Min(timedMoveSpeedMultiplier, Mathf.Clamp(multiplier, 0.1f, 1f));
        timedMoveSpeedMultiplierTimer = Mathf.Max(timedMoveSpeedMultiplierTimer, seconds);
    }

    public void SetHazardMoveSpeedMultiplier(float multiplier)
    {
        hazardMoveSpeedMultiplier = Mathf.Clamp(multiplier, 0.1f, 1f);
    }

    public void ClearHazardSlow()
    {
        hazardMoveSpeedMultiplier = 1f;
    }

    public void ResetTurnStatus()
    {
        hoverRemaining=0;
        timedMoveSpeedMultiplier = 1f;
        timedMoveSpeedMultiplierTimer = 0f;
        hazardMoveSpeedMultiplier = 1f;
        externalMotionTimer = 0f;
        RestoreColliderFriction();
        ClearFallDamageImmunity();
        ResetInput();
    }

    public void StopHorizontalMovement()
    {
        if (body == null)
        {
            return;
        }

        Vector2 velocity = body.linearVelocity;
        if (ShouldPreserveExternalMotion(velocity))
        {
            return;
        }

        velocity.x = 0f;
        body.linearVelocity = velocity;
    }

    private bool ShouldPreserveExternalMotion(Vector2 velocity)
    {
        return externalMotionTimer > 0f &&
               (!isGrounded || velocity.y > ExternalMotionGroundedYThreshold || noFrictionTimer > 0f);
    }

#if ENABLE_INPUT_SYSTEM
    private void ReadInputSystemKeyboard()
    {
        Keyboard keyboard = Keyboard.current;

        horizontalInput = 0f;
        if (keyboard != null && keyboard.aKey.isPressed) horizontalInput -= 1f;
        if (keyboard != null && keyboard.dKey.isPressed) horizontalInput += 1f;
        horizontalInput = Mathf.Clamp(horizontalInput + ObjectHeadGamepadInput.MoveX(), -1f, 1f);
        UpdateFacingFromMovement();

        bool wasJumpHeld = jumpHeld;
        bool allowGamepadJump = powerChargeController == null || !powerChargeController.IsCharging;
        bool gamepadJumpHeld = allowGamepadJump && ObjectHeadGamepadInput.IsJumpHeld();
        bool gamepadJumpPressed = allowGamepadJump && ObjectHeadGamepadInput.WasJumpPressed();
        jumpHeld = (keyboard != null &&
                    (keyboard.wKey.isPressed ||
                     keyboard.enterKey.isPressed ||
                     keyboard.numpadEnterKey.isPressed)) ||
                   gamepadJumpHeld;
        if ((keyboard != null &&
             (keyboard.wKey.wasPressedThisFrame ||
              keyboard.enterKey.wasPressedThisFrame ||
              keyboard.numpadEnterKey.wasPressedThisFrame)) ||
            gamepadJumpPressed)
        {
            jumpRequested = true;
            unsentJumpPress = true;
        }

        if (wasJumpHeld && !jumpHeld)
        {
            jumpReleased = true;
        }
    }
#else
    private void ReadLegacyKeyboard()
    {
        horizontalInput = 0f;
        if (Input.GetKey(KeyCode.A)) horizontalInput -= 1f;
        if (Input.GetKey(KeyCode.D)) horizontalInput += 1f;
        UpdateFacingFromMovement();

        bool wasJumpHeld = jumpHeld;
        jumpHeld = Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.Return) || Input.GetKey(KeyCode.KeypadEnter);
        if (Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
        {
            jumpRequested = true;
            unsentJumpPress = true;
        }

        if (wasJumpHeld && !jumpHeld)
        {
            jumpReleased = true;
        }
    }
#endif

    private void UpdateFacingFromMovement()
    {
        if (horizontalInput < -0.01f)
        {
            characterVisual?.SetFacingRight(false);
        }
        else if (horizontalInput > 0.01f)
        {
            characterVisual?.SetFacingRight(true);
        }
    }

    private void ResetInput()
    {
        jumpWindow.Reset();
        unsentJumpPress = false;
        horizontalInput = 0f;
        jumpRequested = false;
        jumpHeld = false;
        jumpReleased = false;
    }

    private float GetFallingGravityMultiplier()
    {
        if (gravityReturnDuration > 0f && fallGravityTimer < gravityReturnDuration)
        {
            return Mathf.Lerp(heldJumpGravityMultiplier, 1f, fallGravityTimer / gravityReturnDuration);
        }

        float accelerationTime = Mathf.Max(0f, fallGravityTimer - gravityReturnDuration);
        return Mathf.Min(1f + accelerationTime * fallGravityIncreasePerSecond, maxGravityMultiplier);
    }

    private void UpdateTemporaryMoveSpeedMultiplier()
    {
        if (timedMoveSpeedMultiplierTimer <= 0f)
        {
            timedMoveSpeedMultiplier = 1f;
            return;
        }

        timedMoveSpeedMultiplierTimer = Mathf.Max(0f, timedMoveSpeedMultiplierTimer - Time.fixedDeltaTime);
        if (timedMoveSpeedMultiplierTimer <= 0f)
        {
            timedMoveSpeedMultiplier = 1f;
        }
    }

    private void UpdateIceSurface()
    {
        IsOnIce=false;
        if(surfaceTerrain==null)surfaceTerrain=FindAnyObjectByType<TerrainManager>();
        if(isGrounded && surfaceTerrain!=null && bodyCollider!=null)
        {
            var bounds=bodyCollider.bounds;
            for(int i=-1;i<=1 && !IsOnIce;i++)
            {
                var from=new Vector2(bounds.center.x+i*bounds.extents.x*.65f,bounds.min.y+.04f);
                IsOnIce=surfaceTerrain.TryCheckTerrainHit(from,from+Vector2.down*(groundCheckDistance+.16f),out var hit) && hit.terrainType==TerrainType.Ice;
            }
        }
        if(IsOnIce && bodyCollider!=null)bodyCollider.sharedMaterial=GetNoFrictionMaterial();
        else if(noFrictionTimer<=0)RestoreColliderFriction();
    }

    private void UpdateNoFrictionTimer()
    {
        if (noFrictionTimer <= 0f)
        {
            return;
        }

        noFrictionTimer = Mathf.Max(0f, noFrictionTimer - Time.fixedDeltaTime);
        if (noFrictionTimer <= 0f)
        {
            RestoreColliderFriction();
        }
    }

    private void RestoreColliderFriction()
    {
        noFrictionTimer = 0f;
        if (bodyCollider != null && bodyCollider.sharedMaterial == noFrictionMaterial)
        {
            bodyCollider.sharedMaterial = originalColliderMaterial;
        }
    }

    private static PhysicsMaterial2D GetNoFrictionMaterial()
    {
        if (noFrictionMaterial != null)
        {
            return noFrictionMaterial;
        }

        noFrictionMaterial = new PhysicsMaterial2D("TemporaryNoFriction")
        {
            friction = 0f,
            bounciness = 0f
        };
        noFrictionMaterial.hideFlags = HideFlags.HideAndDontSave;
        return noFrictionMaterial;
    }

    private bool CheckGrounded()
    {
        ContactFilter2D filter = new ContactFilter2D();
        filter.useTriggers = false;
        filter.SetLayerMask(groundLayer);
        filter.useLayerMask = true;
        if (bodyCollider == null) return false;
        int count = bodyCollider.Cast(Vector2.down, filter, groundHits, groundCheckDistance);
        for (int i=0;i<count;i++)
            if (groundHits[i].normal.y >= .55f) return true;
        return false; // Side walls do not replenish the ledge-jump window.
    }

    private void UpdateFallDamageImmunity()
    {
        if (!ignoreFallDamageUntilGrounded)
        {
            return;
        }

        fallDamageImmunityRemaining = Mathf.Max(0f, fallDamageImmunityRemaining - Time.fixedDeltaTime);
        if (fallDamageImmunityRemaining <= 0f)
        {
            ClearFallDamageImmunity();
            return;
        }

        if (!isGrounded)
        {
            leftGroundDuringImmunity = true;
            groundedStabilityTimer = 0f;
            return;
        }

        if (!leftGroundDuringImmunity)
        {
            return;
        }

        groundedStabilityTimer += Time.fixedDeltaTime;
        if (groundedStabilityTimer >= jetJumpGroundedStabilitySeconds)
        {
            ClearFallDamageImmunity();
        }
    }
}
