using System;
using System.Collections;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D))]
public class CharacterCombat : MonoBehaviour
{
    public static event Action<Vector2,float> DamagePresented;
    [SerializeField, Min(1)] private int maxHp = 100;
    [SerializeField, Min(0.1f)] private float throwPower = 1f;
    [SerializeField, Min(0.1f)] private float knockbackResistance = 1f;
    [SerializeField] private Color hitFlashColor = new Color(1f, 0.2f, 0.2f, 1f);
    [SerializeField] private Color deadColor = new Color(0.25f, 0.25f, 0.25f, 1f);
    [SerializeField, Min(0.01f)] private float hitFlashSeconds = 0.15f;
    [SerializeField, Min(0f)] private float knockbackControlLockSeconds = 0.9f;
    [SerializeField, Min(0f)] private float knockbackNoFrictionSeconds = 0.2f;

    [Header("Explosion Knockback")]
    [SerializeField, Min(1f)] private float fallbackPixelsPerUnit = 100f;
    [SerializeField, Min(0f)] private float explosionRadiusPerDamage = 1.2f;
    [SerializeField, Min(0f)] private float explosionKnockbackPerDamage = 11.3f;
    [SerializeField, Min(0f)] private float maxExplosionKnockbackPxPerSecond = 1200f;
    [SerializeField, Min(0f)] private float explosionUpwardBias = 0.25f;

    [Header("Health Label")]
    [SerializeField] private bool showHealthLabel = true;
    [SerializeField] private Vector2 healthLabelOffset = new Vector2(0f, 0.36f);
    [SerializeField, Min(0.01f)] private float healthLabelCharacterSize = 0.11f;
    [SerializeField, Min(0f)] private float healthLabelAnimationSeconds = 0.3f;
    [SerializeField] private Color healthyLabelColor = Color.white;
    [SerializeField] private Color deadLabelColor = new Color(0.65f, 0.65f, 0.65f, 1f);
    [SerializeField] private Color healthLabelShadowColor = new Color(0f, 0f, 0f, 0.8f);
    [SerializeField] private int healthLabelSortingOrder = 70;

    [Header("Damage Popup")]
    [SerializeField] private Vector2 damagePopupOffset = new Vector2(0f, 0.54f);
    [SerializeField, Min(0.01f)] private float damagePopupCharacterSizeMultiplier = 0.75f;
    [SerializeField, Min(0.01f)] private float damagePopupSeconds = 0.7f;
    [SerializeField, Min(0f)] private float damagePopupRiseDistance = 1.68f;
    [SerializeField] private Color damagePopupColor = new Color(1f, 0.05f, 0.05f, 1f);
    [SerializeField] private Color damagePopupShadowColor = new Color(0f, 0f, 0f, 0.85f);

    private Rigidbody2D body;
    private SpriteRenderer spriteRenderer;
    private Collider2D bodyCollider;
    private TurnCharacterController turnController;
    private CharacterVisual characterVisual;
    private TurnManager turnManager;
    private TerrainManager terrainManager;
    private ObjectHeadTeamMember teamMember;
    private Color originalColor = Color.white;
    private Coroutine hitFlashRoutine;
    private Coroutine healthLabelAnimationRoutine;
    private int currentHp;
    private int displayedHp;
    private int pendingDamage;
    private bool isDead;
    private Transform healthLabelRoot;
    private TextMesh healthLabelText;
    private TextMesh healthLabelShadow;
    private string lastHealthLabelText;
    private Coroutine damagePopupRoutine;
    private Transform damagePopupRoot;
    private TextMesh damagePopupText;
    private TextMesh damagePopupShadow;

    public event Action<CharacterCombat> Died;

    public int CurrentHp => currentHp;
    public bool UseExternalHealth { get; set; }
    public void ApplyNetworkHealth(int hp, int pending, int shield=0)
    {
        if (!UseExternalHealth) return;
        int previousHp=currentHp,previousPending=pendingDamage;
        currentHp = Mathf.Clamp(hp, 0, maxHp);
        pendingDamage = Mathf.Max(0, pending);
        shieldAbsorption = Mathf.Max(0, shield);
        // Repeated snapshots must not restart the same animation every network tick.
        if(currentHp!=previousHp)AnimateHealthLabelTo(currentHp);
        if(currentHp<previousHp){ShowDamagePopup(previousHp-currentHp);FlashHit();}
        else if(pendingDamage>previousPending)FlashHit();
        if (currentHp == 0) Die(true);
    }
    public int MaxHp => maxHp;
    public int PendingDamage => pendingDamage;
    public float ThrowPower => throwPower;
    public float KnockbackResistance => knockbackResistance;
    public bool IsDead => isDead;
    public bool ShouldIgnoreFallDamage =>
        turnController != null && turnController.IgnoreFallDamageUntilGrounded;
    public Vector2 KnockbackCenter => bodyCollider != null ? (Vector2)bodyCollider.bounds.center : (Vector2)transform.position;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        spriteRenderer = GetComponent<SpriteRenderer>();
        turnController = GetComponent<TurnCharacterController>();
        bodyCollider = GetComponent<Collider2D>();
        characterVisual = GetComponent<CharacterVisual>();
        turnManager = FindTurnManager();
        terrainManager = FindTerrainManager();
        teamMember = GetComponent<ObjectHeadTeamMember>();
        currentHp = maxHp;
        displayedHp = currentHp;

        if (spriteRenderer != null)
        {
            originalColor = spriteRenderer.color;
        }

        EnsureHealthLabel();
        RefreshHealthLabel();
    }

    private void LateUpdate()
    {
        UpdateHealthLabelPosition();
    }

    public void ConfigureStats(int hp, float throwPowerMultiplier, float knockbackResistanceValue)
    {
        maxHp = Mathf.Max(1, hp);
        throwPower = Mathf.Max(0.1f, throwPowerMultiplier);
        knockbackResistance = Mathf.Max(0.1f, knockbackResistanceValue);
        currentHp = maxHp;
        displayedHp = currentHp;
        pendingDamage = 0;
        isDead = false;
        StopHealthLabelAnimation();
        StopDamagePopup();
        RefreshHealthLabel();

        if (bodyCollider != null)
        {
            bodyCollider.enabled = true;
        }

        if (body != null)
        {
            body.simulated = true;
        }
    }

    public void TakeDamage(int damage)
    {
        if (UseExternalHealth || ObjectHeadCaptivity.Captured(this)) return;
        if (isDead || damage <= 0)
        {
            return;
        }

        if(shieldAbsorption>0){damage=Mathf.Max(0,damage-shieldAbsorption);shieldAbsorption=0;}
        if(damage==0)return;
        if (ShouldDeferDamage())
        {
            pendingDamage += damage;
            FlashHit();
            Debug.Log($"{name} queued {damage} damage until residual time ends. Pending: {pendingDamage}.");
            return;
        }

        ApplyDamageNow(damage);
    }

    public void ApplyCaptivityDamage(int damage)
    {
        if(UseExternalHealth || isDead || damage<=0 || !ObjectHeadCaptivity.Captured(this))return;
        ShowDamagePopup(damage);ApplyDamageNow(damage);
    }

    public int Heal(int amount)
    {
        // Clients receive HP from the host. Healing never revives eliminated characters.
        if (UseExternalHealth || isDead || amount <= 0) return 0;
        int restored = Mathf.Min(amount, maxHp-currentHp);
        currentHp += restored;
        AnimateHealthLabelTo(currentHp);
        return restored;
    }

    public void ApplyStatusDamage(int amount)
    {
        if (UseExternalHealth || !ObjectHeadCommonAuthority.CanWrite || isDead || amount <= 0) return;
        int damage = Mathf.Max(0, amount - shieldAbsorption);
        shieldAbsorption = 0;
        if (damage <= 0) return;
        ShowDamagePopup(damage);
        ApplyDamageNow(damage);
    }

    private int shieldAbsorption;
    public int ShieldAbsorption=>shieldAbsorption;
    public void GrantShield(int amount){if(!UseExternalHealth && !isDead)shieldAbsorption=Mathf.Max(shieldAbsorption,Mathf.Max(0,amount));}

    public int ApplyPendingDamage()
    {
        if (UseExternalHealth) return 0;
        if (isDead || pendingDamage <= 0)
        {
            pendingDamage = 0;
            return 0;
        }

        int damage = pendingDamage;
        pendingDamage = 0;
        ShowDamagePopup(damage);
        ApplyDamageNow(damage);
        return damage;
    }

    private void ApplyDamageNow(int damage)
    {
        currentHp = Mathf.Max(0, currentHp - damage);
        AnimateHealthLabelTo(currentHp);
        Debug.Log($"{name} HP: {currentHp}/{maxHp}");

        if (currentHp <= 0)
        {
            Die(false);
            return;
        }

        FlashHit();
    }

    public void ApplyKnockback(Vector2 force)
    {
        if (UseExternalHealth || isDead || body == null || ObjectHeadCaptivity.Captured(this))
        {
            return;
        }

        Vector2 velocity = body.linearVelocity;
        if (velocity.y < 0f)
        {
            velocity.y = 0f;
            body.linearVelocity = velocity;
        }

        turnController?.PreserveExternalMotion(knockbackControlLockSeconds);
        turnController?.SuppressGroundFriction(knockbackNoFrictionSeconds);
        body.AddForce(force * ObjectHeadRoundEvents.KnockbackMultiplier / knockbackResistance, ForceMode2D.Impulse);
    }

    public void ApplyExplosionKnockback(Vector2 explosionCenterWorld, float maxDamage)
    {
        if (UseExternalHealth || isDead || body == null || maxDamage <= 0f || ObjectHeadCaptivity.Captured(this))
        {
            return;
        }

        float pixelsPerUnit = ResolvePixelsPerUnit();
        Vector2 characterCenterWorld = KnockbackCenter;
        float distancePx = Vector2.Distance(explosionCenterWorld, characterCenterWorld) * pixelsPerUnit;
        float blastRadiusPx = Mathf.Max(0f, maxDamage * explosionRadiusPerDamage);
        if (blastRadiusPx <= 0f)
        {
            return;
        }

        float falloff = Mathf.Clamp01(1f - distancePx / blastRadiusPx);
        if (falloff <= 0f)
        {
            return;
        }

        float maxKnockbackSpeedPxPerSecond = Mathf.Min(
            maxDamage * explosionKnockbackPerDamage,
            maxExplosionKnockbackPxPerSecond);
        float knockbackSpeedPxPerSecond = maxKnockbackSpeedPxPerSecond * falloff;
        float knockbackSpeedUnitsPerSecond = knockbackSpeedPxPerSecond / pixelsPerUnit;

        Vector2 direction = characterCenterWorld - explosionCenterWorld;
        if (direction.sqrMagnitude < 0.0001f)
        {
            direction = Vector2.up;
        }
        else
        {
            direction.Normalize();
        }

        direction = (direction + Vector2.up * explosionUpwardBias).normalized;

        turnController?.PreserveExternalMotion(knockbackControlLockSeconds);
        turnController?.SuppressGroundFriction(knockbackNoFrictionSeconds);

        Vector2 velocity = body.linearVelocity + direction * knockbackSpeedUnitsPerSecond * ObjectHeadRoundEvents.KnockbackMultiplier;
        float maxExplosionVelocityCapUnits = maxExplosionKnockbackPxPerSecond / pixelsPerUnit;
        body.linearVelocity = Vector2.ClampMagnitude(velocity, maxExplosionVelocityCapUnits);
    }

    public void Die()
    {
        if (UseExternalHealth) return;
        Die(true);
    }

    private void Die(bool updateHealthLabelImmediately)
    {
        if (isDead)
        {
            return;
        }

        isDead = true;
        ObjectHeadComicCaption.Show(KnockbackCenter, "털썩!", "THUD!", new Color(1f,.87f,.65f));
        currentHp = 0;
        pendingDamage = 0;
        if (updateHealthLabelImmediately)
        {
            StopHealthLabelAnimation();
            displayedHp = 0;
            RefreshHealthLabel();
        }
        turnController?.ClearFallDamageImmunity();
        turnController?.SetControlEnabled(false);
        turnController?.StopHorizontalMovement();

        if (body != null)
        {
            body.linearVelocity = Vector2.zero;
            body.simulated = false;
        }

        if (bodyCollider != null)
        {
            bodyCollider.enabled = false;
        }

        if (characterVisual != null)
        {
            characterVisual.SetDead(deadColor);
        }
        else if (spriteRenderer != null)
        {
            spriteRenderer.color = deadColor;
        }

        Debug.Log($"{name} died.");
        Died?.Invoke(this);
    }

    private bool ShouldDeferDamage()
    {
        if (turnManager == null)
        {
            turnManager = FindTurnManager();
        }

        return turnManager != null && turnManager.DefersCombatDamage;
    }

    private void EnsureHealthLabel()
    {
        if (!showHealthLabel)
        {
            return;
        }

        Transform existingRoot = transform.Find("HealthLabel");
        if (existingRoot != null && existingRoot.GetComponent<Canvas>() != null)
        {
            Destroy(existingRoot.gameObject);
            existingRoot = null;
        }

        healthLabelRoot = existingRoot != null
            ? existingRoot
            : new GameObject("HealthLabel").transform;
        healthLabelRoot.SetParent(transform, false);
        healthLabelRoot.localRotation = Quaternion.identity;
        healthLabelRoot.localScale = Vector3.one;

        healthLabelShadow = GetOrCreateHealthText("HealthLabelShadow", healthLabelShadowColor, healthLabelSortingOrder);
        healthLabelShadow.transform.SetParent(healthLabelRoot, false);
        healthLabelShadow.transform.localPosition = new Vector3(0.035f, -0.035f, 0f);

        healthLabelText = GetOrCreateHealthText("HealthLabelText", healthyLabelColor, healthLabelSortingOrder + 1);
        healthLabelText.transform.SetParent(healthLabelRoot, false);
        healthLabelText.transform.localPosition = Vector3.zero;
    }

    private TextMesh GetOrCreateHealthText(string objectName, Color color, int sortingOrder)
    {
        Transform child = healthLabelRoot.Find(objectName);
        if (child == null)
        {
            child = new GameObject(objectName).transform;
        }

        TextMesh textMesh = child.GetComponent<TextMesh>();
        if (textMesh == null)
        {
            textMesh = child.gameObject.AddComponent<TextMesh>();
        }

        textMesh.anchor = TextAnchor.MiddleCenter;
        textMesh.alignment = TextAlignment.Center;
        textMesh.fontSize = 64;
        textMesh.characterSize = healthLabelCharacterSize;
        textMesh.color = color;

        MeshRenderer renderer = child.GetComponent<MeshRenderer>();
        if (renderer != null)
        {
            renderer.sortingOrder = sortingOrder;
        }

        return textMesh;
    }

    private void RefreshHealthLabel()
    {
        if (!showHealthLabel)
        {
            if (healthLabelRoot != null)
            {
                healthLabelRoot.gameObject.SetActive(false);
            }
            return;
        }

        if (healthLabelRoot == null || healthLabelText == null || healthLabelShadow == null)
        {
            EnsureHealthLabel();
        }

        if (healthLabelRoot == null || healthLabelText == null || healthLabelShadow == null)
        {
            return;
        }

        string text = Mathf.Clamp(displayedHp, 0, maxHp).ToString();
        if (text != lastHealthLabelText)
        {
            healthLabelText.text = text;
            healthLabelShadow.text = text;
            lastHealthLabelText = text;
        }

        Color labelColor = ResolveHealthLabelColor();
        healthLabelText.color = labelColor;
        healthLabelShadow.color = healthLabelShadowColor;
        healthLabelText.characterSize = healthLabelCharacterSize;
        healthLabelShadow.characterSize = healthLabelCharacterSize;
        healthLabelRoot.gameObject.SetActive(true);
    }

    private void AnimateHealthLabelTo(int targetHp)
    {
        if (!showHealthLabel)
        {
            displayedHp = Mathf.Clamp(targetHp, 0, maxHp);
            return;
        }

        if (healthLabelRoot == null || healthLabelText == null || healthLabelShadow == null)
        {
            EnsureHealthLabel();
        }

        StopHealthLabelAnimation();
        healthLabelAnimationRoutine = StartCoroutine(AnimateHealthLabelRoutine(Mathf.Clamp(targetHp, 0, maxHp)));
    }

    private IEnumerator AnimateHealthLabelRoutine(int targetHp)
    {
        int startHp = Mathf.Clamp(displayedHp, 0, maxHp);
        float duration = Mathf.Max(0f, healthLabelAnimationSeconds);
        float elapsed = 0f;

        if (duration <= 0f || startHp == targetHp)
        {
            displayedHp = targetHp;
            RefreshHealthLabel();
            healthLabelAnimationRoutine = null;
            yield break;
        }

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            displayedHp = Mathf.RoundToInt(Mathf.Lerp(startHp, targetHp, t));
            RefreshHealthLabel();
            yield return null;
        }

        displayedHp = targetHp;
        RefreshHealthLabel();
        healthLabelAnimationRoutine = null;
    }

    private void StopHealthLabelAnimation()
    {
        if (healthLabelAnimationRoutine != null)
        {
            StopCoroutine(healthLabelAnimationRoutine);
            healthLabelAnimationRoutine = null;
        }
    }

    private void ShowDamagePopup(int damage)
    {
        if(damage>0)DamagePresented?.Invoke(transform.position,Mathf.Max(.9f,damagePopupSeconds));
        if (!showHealthLabel || damage <= 0)
        {
            return;
        }

        StopDamagePopup();

        damagePopupRoot = new GameObject("DamagePopup").transform;
        damagePopupRoot.SetParent(transform, false);
        damagePopupRoot.localRotation = Quaternion.identity;
        damagePopupRoot.localScale = Vector3.one;

        string damageText = damage.ToString();
        damagePopupShadow = CreateDamagePopupText(
            "DamagePopupShadow",
            damageText,
            damagePopupShadowColor,
            healthLabelSortingOrder + 2,
            new Vector3(0.03f, -0.03f, 0f));
        damagePopupText = CreateDamagePopupText(
            "DamagePopupText",
            damageText,
            damagePopupColor,
            healthLabelSortingOrder + 3,
            Vector3.zero);

        Vector3 startPosition = CalculateDamagePopupStartPosition();
        damagePopupRoutine = StartCoroutine(DamagePopupRoutine(startPosition));
    }

    private TextMesh CreateDamagePopupText(string objectName, string text, Color color, int sortingOrder, Vector3 localPosition)
    {
        Transform child = new GameObject(objectName).transform;
        child.SetParent(damagePopupRoot, false);
        child.localPosition = localPosition;

        TextMesh textMesh = child.gameObject.AddComponent<TextMesh>();
        textMesh.anchor = TextAnchor.MiddleCenter;
        textMesh.alignment = TextAlignment.Center;
        textMesh.fontSize = 64;
        textMesh.characterSize = healthLabelCharacterSize * damagePopupCharacterSizeMultiplier;
        textMesh.color = color;
        textMesh.text = text;

        MeshRenderer renderer = child.GetComponent<MeshRenderer>();
        if (renderer != null)
        {
            renderer.sortingOrder = sortingOrder;
        }

        return textMesh;
    }

    private IEnumerator DamagePopupRoutine(Vector3 startPosition)
    {
        float duration = Mathf.Max(.9f, damagePopupSeconds);
        float elapsed = 0f;
        Camera view = Camera.main;
        float normalView = ObjectHeadCameraTuning.Load()?.characterViewSize ?? 5.5f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            if (damagePopupRoot != null)
            {
                // Readable pop-and-settle instead of a constant-speed number flying away.
                float rise = Mathf.Sin(t * Mathf.PI * .5f);
                damagePopupRoot.position = startPosition + Vector3.up * (damagePopupRiseDistance * rise);
                damagePopupRoot.rotation = Quaternion.identity;
                float viewScale = view != null ? Mathf.Clamp(view.orthographicSize / normalView, 1f, 2.5f) : 1f;
                damagePopupRoot.localScale = Vector3.one * viewScale * (1f + .2f * (1f - Mathf.Clamp01(t / .2f)));
            }

            yield return null;
        }

        ClearDamagePopupObject();
        damagePopupRoutine = null;
    }

    private Vector3 CalculateDamagePopupStartPosition()
    {
        Bounds bounds = bodyCollider != null && bodyCollider.enabled
            ? bodyCollider.bounds
            : new Bounds(transform.position, Vector3.one);

        return new Vector3(
            bounds.center.x + healthLabelOffset.x + damagePopupOffset.x,
            bounds.max.y + damagePopupOffset.y,
            transform.position.z);
    }

    private void StopDamagePopup()
    {
        if (damagePopupRoutine != null)
        {
            StopCoroutine(damagePopupRoutine);
            damagePopupRoutine = null;
        }

        ClearDamagePopupObject();
    }

    private void ClearDamagePopupObject()
    {
        if (damagePopupRoot != null)
        {
            Destroy(damagePopupRoot.gameObject);
        }

        damagePopupRoot = null;
        damagePopupText = null;
        damagePopupShadow = null;
    }

    private Color ResolveHealthLabelColor()
    {
        if (isDead || currentHp <= 0)
        {
            return deadLabelColor;
        }

        if (teamMember == null)
        {
            teamMember = GetComponent<ObjectHeadTeamMember>();
        }

        return teamMember != null
            ? ObjectHeadTeamColors.GetColor(teamMember.PlayerIndex)
            : healthyLabelColor;
    }

    private void UpdateHealthLabelPosition()
    {
        if (!showHealthLabel || healthLabelRoot == null)
        {
            return;
        }

        Bounds bounds = bodyCollider != null
            ? bodyCollider.bounds
            : new Bounds(transform.position, Vector3.one);
        healthLabelRoot.position = new Vector3(
            bounds.center.x + healthLabelOffset.x,
            bounds.max.y + healthLabelOffset.y,
            transform.position.z);
        healthLabelRoot.rotation = Quaternion.identity;
    }

    private static TurnManager FindTurnManager()
    {
#if UNITY_6000_0_OR_NEWER || UNITY_2023_1_OR_NEWER
        return UnityEngine.Object.FindAnyObjectByType<TurnManager>();
#else
        return UnityEngine.Object.FindObjectOfType<TurnManager>();
#endif
    }

    private float ResolvePixelsPerUnit()
    {
        if (terrainManager == null)
        {
            terrainManager = FindTerrainManager();
        }

        return terrainManager != null
            ? Mathf.Max(1f, terrainManager.PixelsPerUnit)
            : Mathf.Max(1f, fallbackPixelsPerUnit);
    }

    private static TerrainManager FindTerrainManager()
    {
#if UNITY_6000_0_OR_NEWER || UNITY_2023_1_OR_NEWER
        return UnityEngine.Object.FindAnyObjectByType<TerrainManager>();
#else
        return UnityEngine.Object.FindObjectOfType<TerrainManager>();
#endif
    }

    private float lastMicroHit=-100;
    private void FlashHit()
    {
        var feedback=ObjectHeadMicroFeedback.Load();
        if(feedback!=null && Time.time-lastMicroHit>=feedback.hitInterval)
        {lastMicroHit=Time.time;ObjectHeadMicroParticles.Emit(ObjectHeadMicroCue.Hit,KnockbackCenter,Vector2.up);}
        if (characterVisual != null)
        {
            characterVisual.PlayHitFlash(hitFlashColor, hitFlashSeconds);
            return;
        }

        if (spriteRenderer == null)
        {
            return;
        }

        if (hitFlashRoutine != null)
        {
            StopCoroutine(hitFlashRoutine);
        }

        hitFlashRoutine = StartCoroutine(FlashHitRoutine());
    }

    private IEnumerator FlashHitRoutine()
    {
        spriteRenderer.color = hitFlashColor;
        yield return new WaitForSeconds(hitFlashSeconds);

        if (!isDead && spriteRenderer != null)
        {
            spriteRenderer.color = originalColor;
        }

        hitFlashRoutine = null;
    }
}
