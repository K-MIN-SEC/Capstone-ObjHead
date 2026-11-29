using System.Collections.Generic;
using UnityEngine;

/// <summary>Host-owned, character-attached effects. Duration counts the victim's own turns.</summary>
[DisallowMultipleComponent]
public sealed class ObjectHeadLiquorStatus : MonoBehaviour
{
    public int SojuTurns { get; private set; }
    public int SojuDamage { get; private set; }
    public int TipsyTurns { get; private set; }
    public int TipsyStacks {get;private set;}
    public bool IsPassedOut=>TipsyTurns>0 && TipsyStacks>=3;
    private int skippingSerial=-1;
    private float skipElapsed;
    public bool IsSkippingTurn=>IsPassedOut && turns!=null && turns.CurrentCharacter==actor && skippingSerial==turns.TurnSerial;
    public static bool PassedOut(Component target)=>target!=null && target.GetComponent<ObjectHeadLiquorStatus>()?.IsPassedOut==true;
    private int appliedSojuSerial, appliedTipsySerial, lastEndedSerial = -1;
    private CharacterCombat combat;
    private TurnCharacterController actor;
    private TurnManager turns;
    private Transform stars;
    public static float MoveSpeedScale(float seconds) => .8f + .25f*Mathf.Sin(seconds*2.3f);
    public static float AimSwayDegrees(float seconds) => 5f*Mathf.Sin(seconds*1.8f)+2f*Mathf.Sin(seconds*3.7f);
    public float MovementMultiplier => TipsyTurns>0 ? MoveSpeedScale(Time.time) : 1f;

    private void Awake()
    {
        combat = GetComponent<CharacterCombat>();
        actor = GetComponent<TurnCharacterController>();
        turns = FindAnyObjectByType<TurnManager>();
        if (turns != null){turns.TurnEnded += OwnTurnEnded;turns.TurnStarted+=OwnTurnStarted;}
        if (combat != null) combat.Died += Died;
    }

    public static int ApplyArea(Vector2 point, float radius, bool whisky, int damage = 4, int duration = 2)
    {
        if (!ObjectHeadCommonAuthority.CanWrite || radius <= 0) return 0;
        var victims = new HashSet<CharacterCombat>();
        foreach (var collider in Physics2D.OverlapCircleAll(point, radius))
        {
            var target = collider.GetComponentInParent<CharacterCombat>();
            if (target == null || target.IsDead || ObjectHeadCaptivity.Captured(target) || !victims.Add(target)) continue;
            var status = target.GetComponent<ObjectHeadLiquorStatus>() ?? target.gameObject.AddComponent<ObjectHeadLiquorStatus>();
            if (whisky) status.ApplyTipsy(duration); else status.ApplySoju(damage, duration);
        }
        return victims.Count;
    }

    public void ApplySoju(int damage, int duration)
    {
        if (!ObjectHeadCommonAuthority.CanWrite || combat == null || combat.IsDead) return;
        // Repeated hits refresh duration; they never create unlimited stacked ticks.
        SojuDamage = Mathf.Clamp(damage, 1, 20);
        SojuTurns = Mathf.Clamp(duration, 1, 2);
        appliedSojuSerial = turns != null ? turns.TurnSerial : 0;
    }

    public void ApplyTipsy(int duration)
    {
        if (!ObjectHeadCommonAuthority.CanWrite || combat == null || combat.IsDead) return;
        TipsyStacks=Mathf.Min(3,TipsyStacks+1);
        TipsyTurns = Mathf.Clamp(duration,1,3);
        appliedTipsySerial = turns != null ? turns.TurnSerial : 0;
        if(IsPassedOut){actor?.SetControlEnabled(false);GetComponent<PowerChargeController>()?.CancelCharge();}
        if(IsPassedOut && turns!=null && turns.CurrentCharacter==actor && !turns.IsActionPending && !turns.IsResidualTimeActive)OwnTurnStarted(actor);
    }

    private void OwnTurnStarted(TurnCharacterController current)
    {
        if(!ObjectHeadCommonAuthority.CanWrite || current!=actor || !IsPassedOut || skippingSerial==turns.TurnSerial)return;
        skippingSerial=turns.TurnSerial;skipElapsed=0;
        ObjectHeadComicCaption.Show(combat.KnockbackCenter,"기절!","K.O.!",new Color(1,.8f,.2f));
    }
    private void ClearTipsyState()
    { TipsyTurns=TipsyStacks=0;skippingSerial=-1;skipElapsed=0; }
    private void TickPassedOut()
    {
        if(!ObjectHeadCommonAuthority.CanWrite || !IsPassedOut || turns==null || turns.CurrentCharacter!=actor || combat.IsDead)return;
        if(turns.IsActionPending || turns.IsResidualTimeActive)return;
        OwnTurnStarted(actor);
        skipElapsed+=Time.deltaTime;
        if(skipElapsed<(ObjectHeadPresentation.Load()?.knockoutCueSeconds??.85f))return;
        int serial=turns.TurnSerial;ClearTipsyState();turns.CompleteStatusSkip(actor,serial);
    }

    private void OwnTurnEnded(TurnCharacterController ending)
    {
        if (!ObjectHeadCommonAuthority.CanWrite || ending != actor || turns.TurnSerial == lastEndedSerial || combat.IsDead) return;
        lastEndedSerial = turns.TurnSerial;
        if (TipsyTurns > 0 && lastEndedSerial > appliedTipsySerial){TipsyTurns--;if(TipsyTurns==0)ClearTipsyState();}
        if (SojuTurns > 0 && lastEndedSerial > appliedSojuSerial)
        {
            SojuTurns--;
            combat.ApplyStatusDamage(SojuDamage);
            ObjectHeadPresentation.Impact(113, combat.KnockbackCenter, .25f);
        }
    }

    public static void ApplyReplica(TurnCharacterController target, int sojuTurns, int damage, int tipsyTurns,int tipsyStacks=0)
    {
        if (target == null || ObjectHeadCommonAuthority.CanWrite) return;
        var status = target.GetComponent<ObjectHeadLiquorStatus>();
        if (status == null && sojuTurns <= 0 && tipsyTurns <= 0) return;
        if (status == null) status = target.gameObject.AddComponent<ObjectHeadLiquorStatus>();
        status.SojuTurns = Mathf.Clamp(sojuTurns, 0, 2);
        status.SojuDamage = Mathf.Clamp(damage, 0, 20);
        status.TipsyTurns = Mathf.Clamp(tipsyTurns, 0, 3);
        status.TipsyStacks=status.TipsyTurns>0?Mathf.Clamp(tipsyStacks,1,3):0;
        if(status.TipsyTurns==0)status.ClearTipsyState();
    }

    public bool AffectsLocalView()
    {
        if (TipsyTurns <= 0 || combat == null || combat.IsDead || turns==null || turns.CurrentCharacter!=actor) return false;
        var member = GetComponent<ObjectHeadTeamMember>();
        if (member == null) return false;
        var match = GameStartData.Instance;
        if (match == null) return turns != null && turns.CurrentCharacter == actor;
        foreach (var player in match.players ?? System.Array.Empty<ObjectHeadPlayerAssignment>())
            if (player.playerIndex == member.PlayerIndex)
                return match.localMatch ? !player.isAi && turns != null && turns.CurrentPlayerIndex == member.PlayerIndex :
                    !player.isAi && player.userId == ObjectHeadNetworkManager.Instance?.LocalUserId;
        return false;
    }

    private void Update()
    {
        TickPassedOut();
        bool visible=combat!=null && !combat.IsDead && TipsyTurns>0;
        if(!visible){if(stars!=null)Destroy(stars.gameObject);return;}
        if(ObjectHeadNetworkManager.Instance?.IsDedicatedWorker==true)return;
        if(stars==null)
        {
            stars=new GameObject("TipsyStars").transform;stars.SetParent(transform,false);
            for(int i=0;i<3;i++)
            {
                var go=new GameObject("Star");go.transform.SetParent(stars,false);var label=go.AddComponent<TextMesh>();
                label.text="★";label.fontSize=48;label.characterSize=.055f;label.anchor=TextAnchor.MiddleCenter;
                label.color=new Color(1,.85f,.2f);var font=ObjectHeadContent.Load()?.uiFont;
                if(font!=null){label.font=font;go.GetComponent<MeshRenderer>().sharedMaterial=font.material;}
                go.GetComponent<MeshRenderer>().sortingOrder=80;
            }
        }
        stars.position=combat.KnockbackCenter+Vector2.up*.65f;
        for(int i=0;i<3;i++){float phase=Time.time*2+i*Mathf.PI*2/3;var child=stars.GetChild(i);child.GetComponent<TextMesh>().text=IsPassedOut?"Z":"★";child.localPosition=new Vector3(Mathf.Cos(phase)*.4f,Mathf.Sin(phase)*.13f,0);}
    }

    private void Died(CharacterCombat unused) { SojuTurns=0;ClearTipsyState(); }
    private void OnDestroy()
    {
        if(stars!=null)Destroy(stars.gameObject);
        if (turns != null){turns.TurnEnded -= OwnTurnEnded;turns.TurnStarted-=OwnTurnStarted;}
        if (combat != null) combat.Died -= Died;
    }
}
