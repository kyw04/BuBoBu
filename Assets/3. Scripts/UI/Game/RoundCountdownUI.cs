using DG.Tweening;
using TMPro;
using UnityEngine;

// 라운드 시작 카운트다운: "라운드 N" 아래에 큰 숫자 3, 2, 1이 초마다 튀어나오고, 싸움이 시작되면 "Fight!"가 터지듯 나왔다 사라짐
// 메시지 Canvas에 붙음. 카운트다운 중에는 GameMessageUI가 패널을 띄우지 않음
public class RoundCountdownUI : MonoBehaviour
{
    [SerializeField] private GameManager game;       // 같은 씬의 GameManager
    [SerializeField] private CanvasGroup group;      // 카운트다운 전체 (제목 + 숫자)
    [SerializeField] private TMP_Text titleText;     // "라운드 N"
    [SerializeField] private TMP_Text numberText;    // 3, 2, 1, Fight!
    [SerializeField] private string startLabel = "Fight!";
    [SerializeField] private Color numberColor = Color.white;
    [SerializeField] private Color startColor = new(1f, 0.85f, 0.2f, 1f);

    [Header("연출")]
    [SerializeField] private float popScale = 1.8f;      // 숫자가 나올 때 이 크기에서 1로 줄어듦
    [SerializeField] private float popDuration = 0.35f;
    [SerializeField] private float startScale = 1.4f;    // "Fight!"가 커지는 크기
    [SerializeField] private float startHold = 0.45f;    // "Fight!"가 머무는 시간
    [SerializeField] private float startFade = 0.3f;     // "Fight!"가 사라지는 시간

    private GamePhase lastPhase = GamePhase.Lobby;
    private int lastNumber = -1;
    private Sequence tween;

    private void Awake() => SetVisible(false);

    private void OnDisable() => tween?.Kill();

    private void Update()
    {
        if (game == null || !game.Object || !game.Object.IsValid)
        {
            if (lastPhase != GamePhase.Lobby) SetVisible(false);
            lastPhase = GamePhase.Lobby;
            return;
        }

        GamePhase phase = game.WaitingReconnect ? GamePhase.Lobby : game.Phase; // 나간 플레이어 기다리는 중엔 숨김
        if (phase == GamePhase.RoundStart)
        {
            if (lastPhase != GamePhase.RoundStart) lastNumber = -1; // 새 카운트다운

            titleText.text = game.LastRoundTimeout && game.LastRoundWinner < 0
                ? $"시간 종료! 무승부\n<size=70%>라운드 {game.Round}</size>"
                : $"라운드 {game.Round}";

            int number = Mathf.Max(1, Mathf.CeilToInt(game.RemainingTime));
            if (number != lastNumber)
            {
                lastNumber = number;
                PlayNumber(number);
            }
        }
        else if (lastPhase == GamePhase.RoundStart && phase == GamePhase.Playing)
        {
            PlayStart();
        }
        else if (phase != GamePhase.Playing && lastPhase != phase)
        {
            tween?.Kill();
            SetVisible(false);
        }

        lastPhase = phase;
    }

    private void PlayNumber(int number)
    {
        tween?.Kill();
        SetVisible(true);
        titleText.gameObject.SetActive(true);
        numberText.text = number.ToString();
        numberText.color = numberColor;

        RectTransform rect = numberText.rectTransform;
        rect.localScale = Vector3.one * popScale;
        numberText.alpha = 0f;
        tween = DOTween.Sequence()
            .SetLink(gameObject)
            .Append(rect.DOScale(1f, popDuration).SetEase(Ease.OutBack))
            .Join(numberText.DOFade(1f, popDuration * 0.5f));
    }

    private void PlayStart()
    {
        tween?.Kill();
        SetVisible(true);
        titleText.gameObject.SetActive(false);
        numberText.text = startLabel;
        numberText.color = startColor;
        numberText.alpha = 1f;

        RectTransform rect = numberText.rectTransform;
        rect.localScale = Vector3.one * 0.6f;
        tween = DOTween.Sequence()
            .SetLink(gameObject)
            .Append(rect.DOScale(startScale, popDuration).SetEase(Ease.OutBack))
            .AppendInterval(startHold)
            .Append(group.DOFade(0f, startFade))
            .Join(rect.DOScale(startScale * 1.3f, startFade).SetEase(Ease.InQuad))
            .OnComplete(() => SetVisible(false));
    }

    private void SetVisible(bool visible)
    {
        if (group == null) return;
        group.alpha = visible ? 1f : 0f;
        if (group.gameObject.activeSelf != visible) group.gameObject.SetActive(visible);
    }
}
