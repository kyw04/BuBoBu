using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 화면 중앙 안내 표시
// - 상태 문구: 서버가 RPC로 보낸 짧은 알림을 일정 시간 표시
// - 메시지 패널: 라운드 시작/증강 선택/게임 종료 단계 동안 화면을 덮는 안내
public class GameMessageUI : MonoBehaviour
{
    [SerializeField] private GameManager game; // 같은 씬의 GameManager
    [SerializeField] private TMP_Text statusText; // 선택 사항
    [SerializeField] private GameObject messagePanel;
    [SerializeField] private TMP_Text messageText;
    [SerializeField] private Button endWaitButton;  // 나간 플레이어를 기다리는 중에 방장에게만 보이는 "바로 끝내기"
    [SerializeField] private TMP_Text spectatorText; // 게임 중에 들어와 관전 중일 때 표시
    [SerializeField] private Button returnLobbyButton; // 게임 종료 화면에서 방장에게만 보이는 "대기실로 돌아가기"

    private Coroutine statusCoroutine;

    private void Awake()
    {
        if (endWaitButton != null)
            endWaitButton.onClick.AddListener(EndWait);
        if (returnLobbyButton != null)
            returnLobbyButton.onClick.AddListener(ReturnLobby);
    }

    private void Update()
    {
        if (game == null || !game.Object || !game.Object.IsValid) return;

        string message = GetMessage(game);
        bool showPanel = message != null;
        if (messagePanel != null && messagePanel.activeSelf != showPanel)
            messagePanel.SetActive(showPanel);
        if (showPanel && messageText != null)
            messageText.text = message;

        SetActive(endWaitButton, game.WaitingReconnect && game.IsLocalHost);
        SetActive(spectatorText, game.IsSpectating);
        SetActive(returnLobbyButton, game.Phase == GamePhase.GameOver && game.IsLocalHost);
    }

    private void ReturnLobby()
    {
        if (game != null && game.Object && game.Object.IsValid && game.Phase == GamePhase.GameOver)
            game.RPC_ReturnToLobbyNow();
    }

    private void EndWait()
    {
        if (game != null && game.Object && game.Object.IsValid && game.WaitingReconnect)
            game.RPC_EndReconnectWait();
    }

    private static void SetActive(Component target, bool active)
    {
        if (target != null && target.gameObject.activeSelf != active)
            target.gameObject.SetActive(active);
    }

    public void ShowStatus(string message, float seconds)
    {
        if (statusText == null) return;

        statusText.text = message;
        if (statusCoroutine != null) StopCoroutine(statusCoroutine);
        statusCoroutine = StartCoroutine(StatusCoroutine(seconds));
    }

    private IEnumerator StatusCoroutine(float seconds)
    {
        yield return new WaitForSeconds(seconds);
        statusText.text = string.Empty;
        statusCoroutine = null;
    }

    // 패널을 띄울 단계면 메시지, 아니면 null
    private static string GetMessage(GameManager game)
    {
        // "N팀"을 그 팀 색으로 표시
        string winner = TeamLabel(game, game.LastRoundWinner);
        string loser = TeamLabel(game, 1 - game.LastRoundWinner);
        // 시간 종료로 끝난 라운드면 앞에 안내를 붙임
        string timeout = game.LastRoundTimeout ? "시간 종료!\n" : string.Empty;

        if (game.WaitingReconnect)
            return $"플레이어가 나갔습니다\n<size=70%>다시 들어오길 기다리는 중...  {Mathf.CeilToInt(game.ReconnectRemainingTime)}</size>";

        return game.Phase switch
        {
            GamePhase.AugmentSelect when game.Round == 0 =>
                $"게임 시작!\n<size=70%>모두 증강 선택 중...  {Mathf.CeilToInt(game.RemainingTime)}</size>",
            GamePhase.AugmentSelect =>
                $"{timeout}{winner} 라운드 승리!\n<size=70%>{loser} 증강 선택 중...  {Mathf.CeilToInt(game.RemainingTime)}</size>",
            GamePhase.RoundStart when game.LastRoundTimeout && game.LastRoundWinner < 0 =>
                $"시간 종료! 무승부\n<size=70%>라운드 {game.Round}  {Mathf.CeilToInt(game.RemainingTime)}</size>",
            GamePhase.RoundStart => $"라운드 {game.Round}  {Mathf.CeilToInt(game.RemainingTime)}",
            GamePhase.GameOver when game.EndedByLeave =>
                $"플레이어가 나가서 게임이 종료됐습니다\n<size=70%>{winner} 승리 · {Mathf.CeilToInt(game.RemainingTime)}초 후 대기실로 돌아갑니다</size>",
            GamePhase.GameOver =>
                $"{winner} 승리!\n<size=70%>{Mathf.CeilToInt(game.RemainingTime)}초 후 대기실로 돌아갑니다</size>",
            _ => null
        };
    }

    // "N팀" 글자를 팀 색으로 감쌈. 팀 색은 플레이어 프리팹의 PlayerColorTag 설정을 그대로 씀
    private static string TeamLabel(GameManager game, int team)
    {
        string label = $"{team + 1}팀";
        if (team < 0) return label;

        foreach (Entity entity in game.Players)
        {
            if (entity == null) continue;
            var colorTag = entity.GetComponentInChildren<Player.PlayerColorTag>();
            if (colorTag != null)
                return $"<color=#{ColorUtility.ToHtmlStringRGB(colorTag.GetTeamColor(team))}>{label}</color>";
        }
        return label;
    }
}
