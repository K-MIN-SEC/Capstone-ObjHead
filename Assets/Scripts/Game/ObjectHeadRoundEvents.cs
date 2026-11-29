using UnityEngine;

public enum ObjectHeadRoundEventKind { None, HeadDelivery, Springy }

/// <summary>One-round changes chosen by the host. Replicas display the transmitted choice.</summary>
[DisallowMultipleComponent]
public sealed class ObjectHeadRoundEvents : MonoBehaviour
{
    public ObjectHeadRoundEventKind Kind { get; private set; }
    public int EventRound { get; private set; }
    public int Delivered { get; private set; }
    public float AnnouncedAt { get; private set; } = -100;
    private TurnManager turns;
    public static ObjectHeadRoundEvents Current { get; private set; }
    public static float KnockbackMultiplier => Current != null && Current.Kind == ObjectHeadRoundEventKind.Springy &&
        Current.turns != null && !Current.turns.IsMatchOver ? 1.2f : 1f;

    public static ObjectHeadRoundEventKind Choose(int seed, int round)
    {
        if (round < 2 || (round - 2) % 3 != 0) return ObjectHeadRoundEventKind.None;
        // Alternate event types, with a seeded first choice. No frame-dependent random stream.
        uint index = unchecked((uint)seed) + (uint)((round - 2) / 3);
        return (index & 1) == 0 ? ObjectHeadRoundEventKind.HeadDelivery : ObjectHeadRoundEventKind.Springy;
    }

    private void Awake()
    {
        Current = this;
        turns = GetComponent<TurnManager>();
        if (ObjectHeadNetworkManager.Instance?.IsDedicatedWorker != true)
        {
            var prefab = Resources.Load<GameObject>("ComicHUD");
            if (prefab != null) Instantiate(prefab,transform,false);
        }
    }

    public void BeginRound(int round)
    {
        if (!ObjectHeadCommonAuthority.CanWrite || round <= EventRound) return;
        var kind = ObjectHeadTraining.Enabled ? ObjectHeadRoundEventKind.None : Choose(GameStartData.Instance?.mapSeed ?? 6974, round);
        SetState(round, kind);
        if (Kind == ObjectHeadRoundEventKind.HeadDelivery)
        {
            Delivered = FindAnyObjectByType<CommonHeadItemSpawner>()?.DeliverBonusHeads(3) ?? 0;
            if (Delivered == 0) SetState(round,ObjectHeadRoundEventKind.Springy);
        }
    }

    private void SetState(int round, ObjectHeadRoundEventKind kind)
    {
        bool changed = Kind != kind || EventRound != round;
        EventRound = round;
        Kind = kind;
        if (changed && kind != ObjectHeadRoundEventKind.None)
        {
            AnnouncedAt = Time.unscaledTime;
            ObjectHeadCombatAudio.Play("charge_full", Camera.main != null ? (Vector2)Camera.main.transform.position : Vector2.zero, .55f);
        }
    }

    public void ApplyReplica(int round, int kind)
    {
        if (ObjectHeadCommonAuthority.CanWrite || round < EventRound || kind < 0 || kind > 2) return;
        SetState(round, (ObjectHeadRoundEventKind)kind);
    }

    public string Title(bool korean) => Kind == ObjectHeadRoundEventKind.HeadDelivery ?
        (korean ? "택배 왔습니다!" : "Special delivery!") : (korean ? "오늘은 좀 잘 튕깁니다!" : "Extra bouncy today!");
    public string Detail(bool korean) => Kind == ObjectHeadRoundEventKind.HeadDelivery ?
        (korean ? "공용머리 최대 3개 추가 배송" : "Up to 3 extra shared heads delivered") :
        (korean ? "이번 라운드만 넉백 +20% · 피해량은 그대로" : "This round: +20% knockback, same damage");

    private void OnDestroy() { if (Current == this) Current = null; }
}
