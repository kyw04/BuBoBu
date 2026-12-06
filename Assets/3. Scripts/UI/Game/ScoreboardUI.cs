using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

// 상단 승리 카운트 표시. 팀별 동그라미 중 이긴 횟수만큼 채워서 보여줌
// 승수가 늘면 새로 채워진 동그라미가 하얗게 빛나며 튀어나오고, 한 판만 더 이기면 되는(매치 포인트) 팀은 동그라미가 두근거림
public class ScoreboardUI : MonoBehaviour
{
    [SerializeField] private GameManager game; // 같은 씬의 GameManager
    [SerializeField] private Image[] team1Circles;
    [SerializeField] private Image[] team2Circles;
    [SerializeField] private Color team1Color = new(0.3f, 0.6f, 1f);
    [SerializeField] private Color team2Color = new(1f, 0.35f, 0.35f);
    [SerializeField] private Color emptyColor = new(1f, 1f, 1f, 0.25f);

    [Header("연출")]
    [SerializeField] private float popScale = 1.8f;        // 새 승수 동그라미가 이 크기에서 1로 돌아옴
    [SerializeField] private float popDuration = 0.45f;
    [SerializeField] private float matchPointPulse = 0.15f; // 매치 포인트 때 두근거리는 크기
    [SerializeField] private float matchPointSpeed = 5f;    // 두근거리는 빠르기 (라디안/초)

    private int shownWins1 = -1;
    private int shownWins2 = -1;
    private bool pulsing1, pulsing2;

    private void Update()
    {
        if (game == null || !game.Object || !game.Object.IsValid) return;

        int wins1 = game.GetWins(0);
        int wins2 = game.GetWins(1);
        if (wins1 != shownWins1)
        {
            Fill(team1Circles, wins1, team1Color, shownWins1);
            shownWins1 = wins1;
        }
        if (wins2 != shownWins2)
        {
            Fill(team2Circles, wins2, team2Color, shownWins2);
            shownWins2 = wins2;
        }

        // 매치 포인트: 게임 중이고 한 판만 더 이기면 됨
        bool inMatch = game.Phase is GamePhase.RoundStart or GamePhase.Playing or GamePhase.AugmentSelect;
        Pulse(team1Circles, wins1, inMatch && wins1 == GameManager.WinsToVictory - 1, ref pulsing1);
        Pulse(team2Circles, wins2, inMatch && wins2 == GameManager.WinsToVictory - 1, ref pulsing2);
    }

    // before: 이전 승수 (-1이면 처음 표시라 연출 없음). 늘어난 동그라미만 튀어나옴
    private void Fill(Image[] circles, int wins, Color color, int before)
    {
        for (int i = 0; i < circles.Length; i++)
        {
            Image circle = circles[i];
            circle.DOKill(complete: true);
            circle.transform.DOKill(complete: true);
            circle.color = i < wins ? color : emptyColor;

            bool gained = before >= 0 && i >= before && i < wins;
            if (!gained) continue;

            float delay = (i - before) * 0.1f;
            circle.color = Color.white;
            circle.transform.localScale = Vector3.one * popScale;
            circle.transform.DOScale(1f, popDuration).SetDelay(delay).SetEase(Ease.OutBack, 3f).SetLink(circle.gameObject);
            circle.DOColor(color, popDuration * 1.5f).SetDelay(delay).SetLink(circle.gameObject);
        }
    }

    private void Pulse(Image[] circles, int wins, bool active, ref bool pulsing)
    {
        if (!active)
        {
            if (!pulsing) return;
            pulsing = false;
            foreach (Image circle in circles) // 승수가 초기화됐을 수도 있으니 전부 되돌림
                if (!DOTween.IsTweening(circle.transform)) circle.transform.localScale = Vector3.one;
            return;
        }

        pulsing = true;
        // '쿵-쿵' 두 번 뛰고 쉼 (체력 낮을 때 박동과 같은 모양)
        float phase = Mathf.Repeat(Time.time * matchPointSpeed / (Mathf.PI * 2f), 1f);
        float beat = Mathf.Max(Bump(phase, 0f, 0.16f), 0.6f * Bump(phase, 0.22f, 0.16f));
        for (int i = 0; i < circles.Length && i < wins; i++)
        {
            if (DOTween.IsTweening(circles[i].transform)) continue; // 방금 채워져 튀어나오는 중
            circles[i].transform.localScale = Vector3.one * (1f + matchPointPulse * beat);
        }
    }

    private static float Bump(float x, float start, float width)
    {
        float t = (x - start) / width;
        return t is >= 0f and <= 1f ? Mathf.Sin(t * Mathf.PI) : 0f;
    }
}
