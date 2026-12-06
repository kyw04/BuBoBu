using System.Collections.Generic;
using System.Text;
using DG.Tweening;
using TMPro;
using UnityEngine;

// 게임 종료 결과 화면: 최종 승리/패배 배너가 사라진 뒤 플레이어별 처치 수와 준 피해를 보여주고 MVP를 강조함
// 메시지 Canvas에 붙음. 게임 종료(GameOver) 단계 동안만 보임 (안내 패널의 "N초 후 대기실로" 문구와 같이 나옴)
public class GameResultUI : MonoBehaviour
{
    [SerializeField] private GameManager game;                // 같은 씬의 GameManager
    [SerializeField] private RoundResultBannerUI resultBanner; // 배너가 떠 있는 동안은 기다림
    [SerializeField] private CanvasGroup group;
    [SerializeField] private TMP_Text tableText;
    [SerializeField] private string mvpLabel = "MVP";
    [SerializeField] private Color mvpColor = new(1f, 0.85f, 0.2f, 1f);
    [SerializeField] private Color headerColor = new(0.75f, 0.75f, 0.75f, 1f);

    [Header("연출")]
    [SerializeField] private float showDuration = 0.35f;
    [SerializeField] private float rowRevealInterval = 0.08f; // 줄이 하나씩 나타나는 간격

    private readonly List<Entity> players = new();
    private readonly StringBuilder builder = new();
    private bool shown;
    private Sequence tween;

    private void Awake() => SetVisible(false);

    private void OnDisable() => tween?.Kill();

    private void Update()
    {
        bool valid = game != null && game.Object && game.Object.IsValid;
        bool want = valid && game.Phase == GamePhase.GameOver && !game.EndedByLeave
                    && (resultBanner == null || !resultBanner.IsPlaying);

        if (want && !shown) Show();
        else if (!want && shown && (!valid || game.Phase != GamePhase.GameOver)) Hide();
    }

    private void Show()
    {
        shown = true;
        int rows = BuildTable();

        tween?.Kill();
        SetVisible(true);
        group.alpha = 0f;
        RectTransform rect = (RectTransform)group.transform;
        rect.localScale = Vector3.one * 0.9f;
        tableText.maxVisibleLines = 0;

        tween = DOTween.Sequence().SetLink(gameObject)
            .Append(group.DOFade(1f, showDuration))
            .Join(rect.DOScale(1f, showDuration).SetEase(Ease.OutBack))
            .Join(DOTween.To(() => tableText.maxVisibleLines, v => tableText.maxVisibleLines = v, rows, rows * rowRevealInterval)
                .SetEase(Ease.Linear));
    }

    private void Hide()
    {
        shown = false;
        tween?.Kill();
        SetVisible(false);
    }

    // 표: 이름 / 처치 / 피해. 이긴 팀 먼저, 같은 팀 안에서는 처치 → 피해 순. MVP(가장 많이 처치, 같으면 피해)는 금색 + 표시
    // 반환: 줄 수 (머리글 포함)
    private int BuildTable()
    {
        players.Clear();
        foreach (Entity entity in game.Players)
        {
            if (entity != null && entity.Object && entity.Object.IsValid)
                players.Add(entity);
        }

        int winner = game.LastRoundWinner;
        players.Sort((a, b) =>
        {
            if (a.Team != b.Team) return a.Team == winner ? -1 : b.Team == winner ? 1 : a.Team.CompareTo(b.Team);
            int byKills = b.Kills.CompareTo(a.Kills);
            return byKills != 0 ? byKills : b.DamageDealt.CompareTo(a.DamageDealt);
        });

        Entity mvp = null;
        foreach (Entity entity in players)
        {
            if (entity.Kills == 0 && entity.DamageDealt <= 0f) continue;
            if (mvp == null || entity.Kills > mvp.Kills || (entity.Kills == mvp.Kills && entity.DamageDealt > mvp.DamageDealt))
                mvp = entity;
        }

        string header = ColorUtility.ToHtmlStringRGB(headerColor);
        builder.Clear();
        builder.Append($"<color=#{header}><size=80%>플레이어<pos=58%>처치<pos=78%>피해</size></color>");
        foreach (Entity entity in players)
        {
            bool isMvp = entity == mvp;
            string name = entity.PlayerName.ToString();
            if (string.IsNullOrEmpty(name)) name = $"{entity.Team + 1}팀";
            string team = ColorUtility.ToHtmlStringRGB(entity.TeamColor);
            string mvpTag = isMvp ? $"  <color=#{ColorUtility.ToHtmlStringRGB(mvpColor)}><size=75%>★ {mvpLabel}</size></color>" : string.Empty;
            string stats = isMvp ? $"<color=#{ColorUtility.ToHtmlStringRGB(mvpColor)}>" : string.Empty;
            string statsEnd = isMvp ? "</color>" : string.Empty;

            builder.Append('\n')
                .Append($"<color=#{team}><noparse>{name}</noparse></color>{mvpTag}")
                .Append($"<pos=58%>{stats}{entity.Kills}{statsEnd}")
                .Append($"<pos=78%>{stats}{Mathf.RoundToInt(entity.DamageDealt)}{statsEnd}");
        }
        tableText.text = builder.ToString();
        return players.Count + 1;
    }

    private void SetVisible(bool visible)
    {
        if (group == null) return;
        if (!visible) group.alpha = 0f;
        if (group.gameObject.activeSelf != visible) group.gameObject.SetActive(visible);
    }
}
