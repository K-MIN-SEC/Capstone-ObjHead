using UnityEngine;
using UnityEngine.UI;

public sealed class ObjectHeadComicHUD : MonoBehaviour
{
    private const float EventBannerSeconds = 2.8f;
    public Text eventTitle, eventDetail, statusText;
    public GameObject eventBacking;
    private TurnManager turns;
    private ObjectHeadRoundEvents events;
    private void Update()
    {
        if (turns == null) turns = FindAnyObjectByType<TurnManager>();
        if (events == null && turns != null) events = turns.GetComponent<ObjectHeadRoundEvents>();
        if (turns == null || events == null) return;
        bool korean = PlayerPrefs.GetInt("ObjectHead.Language", 0) == 0;
        var battle = FindAnyObjectByType<ObjectHeadBattleScreen>();
        bool blocked = battle != null && battle.BlocksCameraInput;
        bool visible = !blocked && !turns.IsMatchOver && !turns.IsNetworkStartPending &&
            events.Kind != ObjectHeadRoundEventKind.None &&
            Time.unscaledTime - events.AnnouncedAt < EventBannerSeconds;
        eventTitle.gameObject.SetActive(visible); eventDetail.gameObject.SetActive(visible);
        if(eventBacking!=null)eventBacking.SetActive(visible);
        if (visible)
        {
            eventTitle.text = events.Title(korean);
            eventDetail.text = events.Detail(korean);
            eventTitle.fontSize = 32; eventDetail.fontSize = 22;
            eventTitle.transform.localScale = Vector3.one;
        }
        var actor = turns.CurrentCharacter;
        var state = actor != null ? actor.GetComponent<ObjectHeadLiquorStatus>() : null;
        statusText.text = "";
        if (state != null && !turns.IsMatchOver && !blocked)
        {
            if (state.SojuTurns > 0) statusText.text = korean ? $"속쓰림 · 내 턴 종료마다 {state.SojuDamage} 피해 / {state.SojuTurns}턴 남음" :
                $"Soju: {state.SojuDamage} damage at own-turn end / {state.SojuTurns} turns left";
            if (state.TipsyTurns > 0) statusText.text += (statusText.text.Length > 0 ? "\n" : "") +
                (state.IsPassedOut ? (korean?"만취 · 다음 행동 1회 기절":"PASSED OUT: skip one own action") :
                korean ? $"취기 {state.TipsyStacks}/3 · 내 턴 {state.TipsyTurns}회 종료 후 해제" : $"Tipsy {state.TipsyStacks}/3: {state.TipsyTurns} own turns left");
        }
    }
}
