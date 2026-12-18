using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 라운드가 끝나면 우리 팀 기준 "승리!" / "패배..."를 화면 가운데에 크게 찍듯이 띄움. 메시지 Canvas에 붙음
// 띠가 가로로 펼쳐진 뒤 글자가 위에서 쾅 내려찍히고, 아래에 팀 승수가 나옴. 잠시 뒤 사라짐
// 띄우는 동안에는 GameMessageUI가 안내 패널을 숨김 (끝나면 "증강 선택 중..." 등이 이어서 나옴)
// 관전 중(내 캐릭터 없음)이면 "N팀 승리!"로 표시. 무승부(라운드 재시작)나 나간 플레이어 때문에 끝난 게임은 띄우지 않음
[DefaultExecutionOrder(-10)] // GameMessageUI보다 먼저 돌아야 라운드가 끝난 프레임에 안내 패널이 한 프레임 비치지 않음
public class RoundResultBannerUI : MonoBehaviour
{
    [SerializeField] private GameManager game;   // 같은 씬의 GameManager
    [SerializeField] private CanvasGroup group;  // 배너 전체
    [SerializeField] private RectTransform band; // 뒤의 어두운 띠
    [SerializeField] private TMP_Text titleText; // 승리! / 패배...
    [SerializeField] private TMP_Text subText;   // 시간 종료 안내 + 승수

    [Header("문구/색")]
    [SerializeField] private string winLabel = "승리!";
    [SerializeField] private string loseLabel = "패배...";
    [SerializeField] private string finalWinLabel = "최종 승리!";
    [SerializeField] private string finalLoseLabel = "최종 패배...";
    [SerializeField] private Color winColor = new(1f, 0.85f, 0.2f, 1f);
    [SerializeField] private Color loseColor = new(0.6f, 0.65f, 0.75f, 1f);

    [Header("소리")]
    [SerializeField] private AudioClip winSound;
    [SerializeField] private AudioClip loseSound;
    [SerializeField] private float timeoutSoundDelay = 1.2f; // 시간 종료로 끝났으면 시간 초과음이 먼저 나오도록 승리/패배음을 미룸

    [Header("연출")]
    [SerializeField] private float bandDuration = 0.15f;  // 띠가 펼쳐지는 시간
    [SerializeField] private float slamScale = 3f;        // 글자가 이 크기에서 1로 내려찍힘
    [SerializeField] private float slamDuration = 0.22f;
    [SerializeField] private float slamShake = 0.35f;     // 내려찍는 순간 화면 흔들림 (이겼을 때만)
    [SerializeField] private float holdDuration = 1.3f;
    [SerializeField] private float fadeDuration = 0.3f;

    private GamePhase lastPhase = GamePhase.Lobby;
    private Sequence tween;

    // 배너를 띄우는 중인지 (GameMessageUI가 안내 패널을 미룰 때 씀)
    public bool IsPlaying => tween != null && tween.IsActive() && tween.IsPlaying();

    // 어느 배너든 띄우는 중인지 (다른 Canvas의 AugmentUI가 증강 선택 창을 미룰 때 씀)
    public static bool AnyPlaying => playingCount > 0;
    private static int playingCount;
    private bool counted;

    private void SetCounted(bool value)
    {
        if (counted == value) return;
        counted = value;
        playingCount += value ? 1 : -1;
    }

    private void Awake() => Hide();

    private void OnDisable()
    {
        tween?.Kill();
        SetCounted(false);
    }

    private void Update()
    {
        if (game == null || !game.Object || !game.Object.IsValid)
        {
            lastPhase = GamePhase.Lobby;
            return;
        }

        GamePhase phase = game.Phase;
        bool roundEnded = lastPhase == GamePhase.Playing
                          && phase is GamePhase.AugmentSelect or GamePhase.GameOver
                          && game.LastRoundWinner >= 0 && !game.EndedByLeave;
        if (roundEnded)
            Play(phase == GamePhase.GameOver);

        lastPhase = phase;
    }

    private void Play(bool final)
    {
        int winner = game.LastRoundWinner;
        Entity local = game.LocalPlayer;

        string title;
        Color color;
        bool won;
        if (local != null)
        {
            won = local.Team == winner;
            title = won ? (final ? finalWinLabel : winLabel) : (final ? finalLoseLabel : loseLabel);
            color = won ? winColor : loseColor;
        }
        else
        {
            won = false;
            title = $"{winner + 1}팀 {(final ? "최종 " : "")}승리!";
            color = TeamColor(winner, winColor);
        }

        titleText.text = title;
        titleText.color = color;
        if (subText != null)
        {
            string timeout = game.LastRoundTimeout ? "시간 종료!  " : string.Empty;
            subText.text = $"{timeout}{TeamText(0, $"{game.GetWins(0)}")}  :  {TeamText(1, $"{game.GetWins(1)}")}";
        }

        AudioClip resultSound = won || local == null ? winSound : loseSound;
        DOVirtual.DelayedCall(game.LastRoundTimeout ? timeoutSoundDelay : 0f, () => EffectPool.PlayUI(resultSound))
            .SetLink(gameObject);

        tween?.Kill();
        SetCounted(true);
        group.gameObject.SetActive(true);
        group.alpha = 1f;
        band.localScale = new Vector3(0f, 1f, 1f);
        RectTransform title_ = titleText.rectTransform;
        title_.localScale = Vector3.one * slamScale;
        titleText.alpha = 0f;
        if (subText != null) subText.alpha = 0f;

        tween = DOTween.Sequence()
            .SetLink(gameObject)
            .Append(band.DOScaleX(1f, bandDuration).SetEase(Ease.OutQuad))
            .Append(title_.DOScale(1f, slamDuration).SetEase(Ease.InQuad))
            .Join(titleText.DOFade(1f, slamDuration * 0.6f))
            .AppendCallback(() => { if (won) CameraShake.Shake(slamShake); })
            .Append(title_.DOPunchScale(Vector3.one * 0.12f, 0.25f, 6, 0.6f));
        if (subText != null)
            tween.Join(subText.DOFade(1f, 0.25f));
        tween.AppendInterval(holdDuration)
            .Append(group.DOFade(0f, fadeDuration))
            .OnComplete(Hide);
    }

    private void Hide()
    {
        SetCounted(false);
        if (group == null) return;
        group.alpha = 0f;
        group.gameObject.SetActive(false);
        if (titleText != null) titleText.rectTransform.localScale = Vector3.one;
    }

    // 팀 색 (플레이어 프리팹의 PlayerColorTag 설정)
    private Color TeamColor(int team, Color fallback)
    {
        foreach (Entity entity in game.Players)
        {
            if (entity == null) continue;
            var colorTag = entity.GetComponentInChildren<Player.PlayerColorTag>();
            if (colorTag != null) return colorTag.GetTeamColor(team);
        }
        return fallback;
    }

    private string TeamText(int team, string text)
        => $"<color=#{ColorUtility.ToHtmlStringRGB(TeamColor(team, Color.white))}>{text}</color>";
}
