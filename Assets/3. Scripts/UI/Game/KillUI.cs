using System.Collections.Generic;
using System.Text;
using DG.Tweening;
using Fusion;
using TMPro;
using UnityEngine;

// 처치 연출. 메시지 Canvas에 붙음
// - 화면 가운데 알림: 내가 처치하면 "처치!", 내가 쓰러지면 "쓰러졌습니다" (상대 이름과 함께 튀어나왔다 사라짐)
// - 처치 기록: 화면 위쪽에 "처치한 사람 ▶ 쓰러진 사람"을 팀 색으로 몇 초간 표시 (모든 플레이어)
public class KillUI : MonoBehaviour
{
    [SerializeField] private GameManager game; // 같은 씬의 GameManager

    [Header("가운데 알림")]
    [SerializeField] private CanvasGroup popupGroup;
    [SerializeField] private TMP_Text popupTitle; // 처치! / 쓰러졌습니다
    [SerializeField] private TMP_Text popupSub;   // 상대 이름
    [SerializeField] private string killLabel = "처치!";
    [SerializeField] private string deathLabel = "쓰러졌습니다";
    [SerializeField] private Color killColor = new(1f, 0.85f, 0.2f, 1f);
    [SerializeField] private Color deathColor = new(0.75f, 0.75f, 0.75f, 1f);
    [SerializeField] private float popScale = 1.6f;
    [SerializeField] private float popDuration = 0.3f;
    [SerializeField] private float popupHold = 1.1f;
    [SerializeField] private float popupFade = 0.35f;

    [Header("처치 기록")]
    [SerializeField] private TMP_Text feedText;
    [SerializeField] private int feedMaxLines = 4;
    [SerializeField] private float feedLifetime = 4f;

    private readonly List<(string line, float time)> feed = new();
    private readonly StringBuilder builder = new();
    private Sequence popupTween;
    private bool feedDirty;

    private void Awake()
    {
        if (popupGroup != null) popupGroup.alpha = 0f;
        if (feedText != null) feedText.text = string.Empty;
    }

    private void OnEnable() => Entity.DiedVisual += OnDied;

    private void OnDisable()
    {
        Entity.DiedVisual -= OnDied;
        popupTween?.Kill();
    }

    private void Update()
    {
        // 오래된 기록 지우기. 라운드가 끝나 다음 라운드가 시작되면 모두 지움
        if (game != null && game.Object && game.Object.IsValid && game.Phase is GamePhase.RoundStart or GamePhase.Lobby && feed.Count > 0)
        {
            feed.Clear();
            feedDirty = true;
        }
        for (int i = feed.Count - 1; i >= 0; i--)
        {
            if (Time.time - feed[i].time < feedLifetime) continue;
            feed.RemoveAt(i);
            feedDirty = true;
        }
        if (feedDirty) RefreshFeed();
    }

    private void OnDied(Entity victim, PlayerRef killerRef)
    {
        if (victim == null || game == null || !game.Object || !game.Object.IsValid || victim.Runner != game.Runner) return;

        Entity killer = FindPlayer(killerRef);
        AddFeed(killer, victim);

        PlayerRef local = game.Runner.LocalPlayer;
        if (local == PlayerRef.None) return;
        if (killer != null && killerRef == local && victim.Object.InputAuthority != local)
            ShowPopup(killLabel, killColor, Name(victim, colored: true));
        else if (victim.Object.InputAuthority == local)
            ShowPopup(deathLabel, deathColor, killer != null ? $"{Name(killer, colored: true)}에게" : string.Empty);
    }

    private void ShowPopup(string title, Color color, string sub)
    {
        if (popupGroup == null || popupTitle == null) return;

        popupTween?.Kill();
        popupTitle.text = title;
        popupTitle.color = color;
        if (popupSub != null) popupSub.text = sub;

        RectTransform rect = (RectTransform)popupGroup.transform;
        rect.localScale = Vector3.one * popScale;
        popupGroup.alpha = 0f;
        popupTween = DOTween.Sequence()
            .SetLink(gameObject)
            .Append(rect.DOScale(1f, popDuration).SetEase(Ease.OutBack))
            .Join(popupGroup.DOFade(1f, popDuration * 0.5f))
            .Append(rect.DOPunchRotation(new Vector3(0f, 0f, 6f), 0.25f, 8, 0.5f))
            .AppendInterval(popupHold)
            .Append(popupGroup.DOFade(0f, popupFade))
            .Join(rect.DOScale(0.85f, popupFade));
    }

    private void AddFeed(Entity killer, Entity victim)
    {
        if (feedText == null) return;

        string line = killer != null
            ? $"{Name(killer, colored: true)}  ▶  {Name(victim, colored: true)}"
            : $"{Name(victim, colored: true)} 쓰러짐";
        feed.Add((line, Time.time));
        while (feed.Count > feedMaxLines) feed.RemoveAt(0);
        feedDirty = true;
    }

    private void RefreshFeed()
    {
        feedDirty = false;
        builder.Clear();
        for (int i = 0; i < feed.Count; i++)
        {
            if (i > 0) builder.Append('\n');
            builder.Append(feed[i].line);
        }
        feedText.text = builder.ToString();
    }

    private Entity FindPlayer(PlayerRef player)
    {
        if (player == PlayerRef.None) return null;
        foreach (Entity entity in game.Players)
        {
            if (entity != null && entity.Object && entity.Object.IsValid && entity.Object.InputAuthority == player)
                return entity;
        }
        return null;
    }

    // 플레이어 이름 (팀 색). 이름이 비어 있으면 "N팀"
    private static string Name(Entity entity, bool colored)
    {
        string name = entity.PlayerName.ToString();
        name = string.IsNullOrEmpty(name) ? $"{entity.Team + 1}팀" : $"<noparse>{name}</noparse>"; // 이름 속 태그 무시
        if (!colored) return name;

        var colorTag = entity.GetComponentInChildren<Player.PlayerColorTag>();
        return colorTag != null
            ? $"<color=#{ColorUtility.ToHtmlStringRGB(colorTag.GetTeamColor(entity.Team))}>{name}</color>"
            : name;
    }
}
