using System.Collections.Generic;
using Fusion;
using PangPangShotNetwork;
using UnityEngine;

public enum GamePhase
{
    Lobby,         // 방 대기실: 팀 선택, 방장이 시작할 때까지 대기
    RoundStart,    // 라운드 시작 카운트다운 (행동 불가)
    Playing,
    AugmentSelect, // 진 팀 증강 선택 (행동 불가)
    GameOver       // 잠시 후 로비로 복귀
}

// 씬에 배치되는 NetworkObject. 라운드 흐름은 서버에서만 진행하고 클라이언트는 Networked 값을 읽기만 함
// 서버는 한 프로세스에서 방(러너)을 여러 개 돌리므로 static 싱글톤 대신 러너별로 조회
public class GameManager : NetworkBehaviour
{
    public const int TeamCount = 2;
    public const int WinsToVictory = 3; // 5판 3선승
    public const int AugmentRankCount = 3; // 게임 시작 시 미리 뽑아두는 증강 랭크 수

    private static readonly Dictionary<NetworkRunner, GameManager> instances = new();

    public static GameManager Get(NetworkRunner runner)
        => runner != null && instances.TryGetValue(runner, out GameManager game) ? game : null;

    [SerializeField] private Transform[] team1SpawnPoints;
    [SerializeField] private Transform[] team2SpawnPoints;
    [SerializeField, Min(1)] private int minPlayersPerTeam = 1; // 각 팀 최소 인원이 차야 시작 가능
    [SerializeField] private float roundStartDelay = 3f;
    [SerializeField] private float roundTimeLimit = 60f; // 시간이 다 되면 남은 체력 퍼센트가 높은 팀이 승리
    [SerializeField] private float augmentTimeLimit = 15f; // 시간 초과 시 남은 선택은 랜덤 적용
    [SerializeField] private float startAugmentTimeLimit = 15f; // 게임 시작 시 전원 증강 선택 제한 시간
    [SerializeField] private float gameOverDuration = 5f;
    [SerializeField] private float emptyRoomTimeout = 30f; // 방을 만든 사람이 안 들어오면 방(러너) 종료
    [SerializeField] private float closeDelay = 1f;         // 방 닫힘 알림(RPC)이 클라이언트에 도착할 여유
    [SerializeField] private float reconnectWaitTime = 30f; // 게임 중에 나간 플레이어가 다시 들어오길 기다리는 시간 (방장은 바로 끝낼 수 있음)
    [SerializeField] private GameMessageUI messageUI;
    [SerializeField] private AugmentDatabase augmentDatabase; // 증강 랭크 순서를 뽑을 때 사용
    [SerializeField] private StageMap[] maps;  // 라운드마다 이 중 하나를 랜덤으로 생성 (0번은 로비 맵)
    [SerializeField] private Transform mapRoot; // 맵을 생성할 부모 (씬 오브젝트여야 방 씬에 속함)

    [Networked] public GamePhase Phase { get; private set; }
    [Networked] public int Round { get; private set; }
    [Networked] public int LastRoundWinner { get; private set; } // 무승부면 -1
    [Networked] public NetworkBool LastRoundTimeout { get; private set; } // 지난 라운드가 시간 종료로 끝났는지
    [Networked] public TickTimer PhaseTimer { get; private set; }
    [Networked] public PlayerRef Host { get; private set; }
    [Networked, Capacity(TeamCount)] private NetworkArray<int> Wins => default;
    [Networked, Capacity(AugmentRankCount)] private NetworkArray<int> AugmentRanks => default; // AugmentRank 값
    // 패배 횟수별로 진 팀이 받는 증강 랭크 (골드 이상, 게임 시작 시 뽑음). 어느 팀이든 N번째로 지면 같은 랭크를 받음
    [Networked, Capacity(WinsToVictory - 1)] private NetworkArray<int> LoserRanks => default;
    [Networked] public int MapIndex { get; private set; } // 현재 맵 (maps 인덱스). 서버만 정함
    // 게임 중에 누가 나가서 돌아오길 기다리는 중 (게임 일시 정지: 행동 불가, 단계 타이머 멈춤)
    [Networked] public NetworkBool WaitingReconnect { get; private set; }
    [Networked] public TickTimer ReconnectTimer { get; private set; }
    [Networked] private float PausedRemaining { get; set; } // 멈춘 순간 단계 타이머의 남은 시간
    [Networked] public NetworkBool EndedByLeave { get; private set; } // 나간 플레이어가 돌아오지 않아 게임이 끝났는지

    private StageMap currentMap;
    public StageMap CurrentMap => currentMap; // 지금 생성된 맵 (서버/클라이언트 각자)
    private int loadedMapIndex = -1;

    private readonly List<Entity> players = new();
    private readonly List<Bullet> bullets = new();
    private float emptyTime;
    private bool closing;
    private TickTimer closeTimer;
    private bool shuttingDown;
    private bool roundPrepared; // 서버 전용: 다음 라운드를 증강 선택 전에 미리 맞춰 뒀는지

    public float RoundTimeLimit { get => roundTimeLimit; private set => roundTimeLimit = value; }
    public bool CanAct => !WaitingReconnect && Phase is GamePhase.Lobby or GamePhase.Playing;
    // 게임 진행 중 (이때 나간 플레이어는 돌아오길 기다리고, 새로 들어온 플레이어는 관전)
    public bool IsInMatch => Phase is GamePhase.RoundStart or GamePhase.Playing or GamePhase.AugmentSelect;
    public float ReconnectRemainingTime => WaitingReconnect ? ReconnectTimer.RemainingTime(Runner) ?? 0f : 0f;
    public int MinPlayersPerTeam => minPlayersPerTeam;
    public bool CanStart => Phase == GamePhase.Lobby
                            && CountPlayers(0) >= minPlayersPerTeam
                            && CountPlayers(1) >= minPlayersPerTeam;
    public int GetWins(int team) => Wins[team];

    // order번째(0부터)로 받는 증강의 랭크. 미리 뽑은 개수를 넘으면 마지막 랭크를 계속 사용
    public AugmentRank GetAugmentRank(int order)
        => (AugmentRank)AugmentRanks[Mathf.Clamp(order, 0, AugmentRankCount - 1)];
    public float RemainingTime => WaitingReconnect ? PausedRemaining : PhaseTimer.RemainingTime(Runner) ?? 0f;
    public string RoomCode => Runner.SessionInfo.IsValid ? Runner.SessionInfo.Name : string.Empty;

    // 이 러너의 플레이어 목록. 공유 리스트를 재사용하므로 순회 중에 다시 호출하지 말 것
    public IReadOnlyList<Entity> Players
    {
        get
        {
            players.Clear();
            Runner.GetAllBehaviours(players);
            return players;
        }
    }

    // 클라이언트 전용: 내가 조종하는 캐릭터 (없으면 null)
    public Entity LocalPlayer
    {
        get
        {
            foreach (Entity entity in Players)
            {
                if (entity != null && entity.Object && entity.Object.IsValid && entity.Object.HasInputAuthority)
                    return entity;
            }
            return null;
        }
    }

    // 클라이언트 전용: 게임 중에 들어와서 내 캐릭터 없이 보고만 있는 중 (대기실로 돌아가면 캐릭터가 생김)
    public bool IsSpectating => Phase != GamePhase.Lobby && LocalPlayer == null;
    public bool IsLocalHost => Runner.LocalPlayer == Host;

    public override void Spawned()
    {
        instances[Runner] = this;
        
        if (HasStateAuthority)
        {
            LastRoundWinner = -1;
            RollAugmentRanks(); // 로비 테스트(offerOnSpawn)용. 게임 시작 시 다시 뽑음
        }

        ApplyMap(); // 늦게 들어온 클라이언트도 현재 맵을 바로 생성
    }

    // 클라이언트는 서버가 바꾼 MapIndex를 따라 맵을 교체
    public override void Render() => ApplyMap();

    // MapIndex와 생성된 맵이 다르면 이전 맵을 지우고 새 맵을 생성 (서버/클라이언트 공통)
    private void ApplyMap()
    {
        if (MapIndex == loadedMapIndex) return;

        loadedMapIndex = MapIndex;
        if (currentMap != null)
        {
            currentMap.gameObject.SetActive(false); // Destroy는 프레임 끝에 처리되므로 충돌체를 먼저 끔
            Destroy(currentMap.gameObject);
            currentMap = null;
        }

        if (maps == null || MapIndex < 0 || MapIndex >= maps.Length || maps[MapIndex] == null)
        {
            if (maps != null && maps.Length > 0)
                Debug.LogWarning($"[GameManager] No map found for map index {MapIndex}.");
            return;
        }

        currentMap = Instantiate(maps[MapIndex], mapRoot != null ? mapRoot : transform);

        // 데디 서버는 렌더링하지 않고, 한 프로세스에서 방 여러 개가 전역 스카이박스를 공유하므로 제외 (호스트 테스트 모드는 적용)
        if (Runner.Mode != SimulationModes.Server && currentMap.Skybox != null)
            RenderSettings.skybox = currentMap.Skybox;
    }

    // 서버 전용: 맵을 바꾸고 같은 틱에 바로 생성 (이어서 하는 부활이 새 맵 스폰 위치를 쓰도록)
    private void ChangeMap(int index)
    {
        MapIndex = index;
        ApplyMap();
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        if (Get(runner) == this)
            instances.Remove(runner);
    }

    public override void FixedUpdateNetwork()
    {
        if (!HasStateAuthority) return;

        if (shuttingDown) return;
        if (closing)
        {
            UpdateClosing();
            return;
        }
        if (CheckHostLeft() || CheckEmptyRoom()) return;
        if (WaitingReconnect)
        {
            UpdateReconnectWait();
            return;
        }

        switch (Phase)
        {
            case GamePhase.RoundStart:
                if (PhaseTimer.Expired(Runner))
                {
                    Phase = GamePhase.Playing;
                    PhaseTimer = TickTimer.CreateFromSeconds(Runner, roundTimeLimit);
                    NotifyRoundStarted();
                }
                break;

            case GamePhase.Playing:
                CheckRoundEnd();
                if (Phase == GamePhase.Playing)
                    CheckRoundTimeout();
                break;

            case GamePhase.AugmentSelect:
                if (IsAugmentSelectDone())
                    StartRound();
                break;

            case GamePhase.GameOver:
                if (PhaseTimer.Expired(Runner))
                    ReturnToLobby();
                break;
        }
    }

    // 서버 전용: 인원이 적은 팀에 배정
    public int GetTeamForNewPlayer() => CountPlayers(0) <= CountPlayers(1) ? 0 : 1;

    public Vector3 GetSpawnPosition(int team, int index)
    {
        Transform[] points = currentMap != null && currentMap.GetSpawnPoints(team).Length > 0
            ? currentMap.GetSpawnPoints(team)
            : team == 0 ? team1SpawnPoints : team2SpawnPoints; // 맵에 스폰 위치가 없으면 씬 스폰 위치
        if (points == null || points.Length == 0) return transform.position;
        return points[index % points.Length].position;
    }

    // 서버 전용: 로비가 아니면 다음 라운드까지 사망 상태로 참가 (게임 중에 들어온 플레이어는 관전하므로 보통 테스트 더미만 해당)
    public void OnPlayerSpawned(Entity entity)
    {
        if (Phase != GamePhase.Lobby)
            entity.Die();
    }

    // 서버 전용: 게임 중에 플레이어가 나감 (캐릭터는 PlayerSpawner가 남겨 둠). 게임을 멈추고 돌아오길 기다림
    public void OnPlayerDisconnected()
    {
        if (!HasStateAuthority || !IsInMatch) return;

        if (!WaitingReconnect)
        {
            PausedRemaining = PhaseTimer.RemainingTime(Runner) ?? 0f;
            WaitingReconnect = true;
        }
        ReconnectTimer = TickTimer.CreateFromSeconds(Runner, reconnectWaitTime); // 또 누가 나가면 다시 처음부터 기다림
        Debug.Log($"[Server] room {RoomCode}: a player left during the game, waiting {reconnectWaitTime}s for them to rejoin");
    }

    // 서버 전용: 모두 돌아오면 이어서 진행, 시간이 다 되면 돌아오지 않은 플레이어를 빼고 판정
    private void UpdateReconnectWait()
    {
        PlayerSpawner spawner = PlayerSpawner.Get(Runner);
        if (spawner == null || spawner.DisconnectedCount == 0)
        {
            ResumeAfterReconnect();
            return;
        }

        if (ReconnectTimer.Expired(Runner))
            GiveUpReconnect();
    }

    // 방장만: 게임 종료 화면에서 기다리지 않고 바로 대기실로
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_ReturnToLobbyNow(RpcInfo info = default)
    {
        if (GetSender(info) != Host || Phase != GamePhase.GameOver) return;
        ReturnToLobby();
    }

    // 방장만: 기다리지 않고 바로 끝내기
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_EndReconnectWait(RpcInfo info = default)
    {
        if (GetSender(info) != Host || !WaitingReconnect) return;
        GiveUpReconnect();
    }

    private void ResumeAfterReconnect()
    {
        WaitingReconnect = false;
        ReconnectTimer = TickTimer.None;
        PhaseTimer = TickTimer.CreateFromSeconds(Runner, PausedRemaining); // 멈췄던 남은 시간부터 다시
    }

    // 돌아오지 않은 플레이어의 캐릭터를 지우고, 한 팀이 비면 남은 팀의 승리로 게임 종료. 둘 다 남아 있으면 이어서 진행
    private void GiveUpReconnect()
    {
        PlayerSpawner spawner = PlayerSpawner.Get(Runner);
        if (spawner != null)
            spawner.RemoveDisconnectedPlayers();
        ResumeAfterReconnect();

        int team1 = CountPlayers(0);
        int team2 = CountPlayers(1);
        if (team1 > 0 && team2 > 0) return;

        if (team1 == 0 && team2 == 0)
        {
            ReturnToLobby();
            return;
        }

        LastRoundWinner = team1 > 0 ? 0 : 1;
        LastRoundTimeout = false;
        EndedByLeave = true;
        Phase = GamePhase.GameOver;
        PhaseTimer = TickTimer.CreateFromSeconds(Runner, gameOverDuration);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_SelectTeam(int team, RpcInfo info = default)
    {
        if (Phase != GamePhase.Lobby) return;
        if (team < 0 || team >= TeamCount) return;

        Entity entity = FindPlayer(GetSender(info));
        if (entity == null || entity.Team == team) return;

        entity.Team = team;
        entity.Revive(GetSpawnPosition(team, CountPlayers(team) - 1)); // 바뀐 팀 진영으로 이동
    }

    // 방장만 시작 가능
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_StartGame(RpcInfo info = default)
    {
        if (GetSender(info) != Host || !CanStart) return;
        RollAugmentRanks();
        OfferStartAugments();
    }

    // RPC를 보낸 플레이어. 호스트가 자기 자신에게 보내면 info.Source가 None으로 들어오므로 로컬 플레이어로 바꿈
    private PlayerRef GetSender(RpcInfo info) => info.IsInvokeLocal ? Runner.LocalPlayer : info.Source;

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_ShowStatus(string message, float seconds)
    {
        if (messageUI != null) messageUI.ShowStatus(message, seconds);
    }

    // 서버 전용: 이번 게임에서 증강을 받을 때마다 차례로 사용할 랭크 순서를 뽑음 (모든 플레이어 공통)
    private void RollAugmentRanks()
    {
        if (augmentDatabase == null)
        {
            Debug.LogWarning("[GameManager] augmentDatabase is not assigned, so no augment rank could be rolled.");
            return;
        }

        for (int i = 0; i < AugmentRankCount; i++)
            AugmentRanks.Set(i, (int)augmentDatabase.RollRank());
        for (int i = 0; i < WinsToVictory - 1; i++)
            LoserRanks.Set(i, (int)augmentDatabase.RollRank(AugmentRank.Gold));
    }

    // 서버 전용: 게임 시작 시 모든 플레이어가 증강을 하나 고르고, 다 고르면(또는 시간 초과) 1라운드 시작
    private void OfferStartAugments()
    {
        PrepareRound(); // 1라운드 맵/위치/체력으로 미리 맞춰 두고 고름
        bool gunChoice = IsLastAugment(0);
        foreach (Entity entity in Players)
        {
            if (entity.TryGetComponent(out AugmentSelector selector))
                selector.OfferAugments(gunChoice);
        }

        Phase = GamePhase.AugmentSelect; // Round == 0이면 시작 증강
        PhaseTimer = TickTimer.CreateFromSeconds(Runner, startAugmentTimeLimit);
    }

    // 팀이 losses번 졌을 때 받는 증강이 그 팀의 마지막 증강인지 (한 번 더 지면 게임이 끝남) → 총 증강
    private static bool IsLastAugment(int losses) => losses >= WinsToVictory - 1;

    private void StartRound()
    {
        // 단계를 먼저 바꿔 둠. 아래에서 예외가 나도 다음 틱에 StartRound가 반복 호출되지 않게
        Round++;
        Phase = GamePhase.RoundStart;
        PhaseTimer = TickTimer.CreateFromSeconds(Runner, roundStartDelay);

        // 증강 선택을 거쳐 왔으면 그때 이미 맞춰 둠 (다시 하면 선택 중에 얻은 라운드 보너스가 지워짐)
        // 무승부로 바로 재시작하는 경우만 여기서 맞춤
        if (!roundPrepared)
            PrepareRound();
        roundPrepared = false;
    }

    // 서버 전용: 다음 라운드 시작 직전 상태로 맞춤 (남은 총알 제거, 맵 교체, 라운드 보너스 초기화, 전원 부활해서 체력 가득·스폰 위치로)
    // 라운드가 끝나 증강 선택에 들어갈 때 미리 불러서, 고르는 동안 다음 라운드 모습이 보이게 함
    private void PrepareRound()
    {
        ClearBullets();
        ChangeMap(StageMap.RollIndex(maps?.Length ?? 0, MapIndex)); // 부활 전에 맵 교체

        var teamIndex = new int[TeamCount];
        foreach (Entity entity in Players)
        {
            entity.ResetRoundStats(); // 부활 전에 초기화해야 원래 최대 체력으로 채워짐
            entity.Revive(GetSpawnPosition(entity.Team, teamIndex[entity.Team]++));
        }
        roundPrepared = true;
    }

    // 라운드 시작 트리거 발동. 효과가 증강을 더 주는 등 플레이어 목록을 다시 읽을 수 있어서 복사해서 돎
    private void NotifyRoundStarted()
    {
        Entity[] entities = new Entity[Players.Count];
        for (int i = 0; i < entities.Length; i++)
            entities[i] = Players[i];

        foreach (Entity entity in entities)
        {
            if (entity != null && !entity.IsDead)
                entity.NotifyRoundStarted();
        }
    }

    private void CheckRoundEnd()
    {
        int alive1 = CountPlayers(0, aliveOnly: true);
        int alive2 = CountPlayers(1, aliveOnly: true);

        if (alive1 > 0 && alive2 > 0) return;

        if (alive1 == 0 && alive2 == 0)
        {
            // 동시 전멸은 무승부로 처리하고 라운드 재시작
            LastRoundWinner = -1;
            LastRoundTimeout = false;
            StartRound();
            return;
        }

        LastRoundTimeout = false;
        EndRound(alive1 > 0 ? 0 : 1);
    }

    // 서버 전용: 라운드 시간이 끝나면 팀별 남은 체력 퍼센트를 비교. 같으면 무승부로 라운드 재시작
    private void CheckRoundTimeout()
    {
        if (!PhaseTimer.Expired(Runner)) return;

        LastRoundTimeout = true;
        float percent1 = GetTeamHealthPercent(0);
        float percent2 = GetTeamHealthPercent(1);

        if (Mathf.Approximately(percent1, percent2))
        {
            LastRoundWinner = -1;
            StartRound();
            return;
        }

        int winner = percent1 > percent2 ? 0 : 1;
        EndRound(winner);
    }

    // 팀원별 남은 체력 비율(현재/최대)의 평균 (0~1). 죽은 팀원은 0으로 계산
    public float GetTeamHealthPercent(int team)
    {
        float total = 0f;
        int count = 0;
        foreach (Entity entity in Players)
        {
            if (entity.Team != team) continue;

            count++;
            if (entity.IsDead) continue;
            total += Mathf.Clamp01(entity.Stats.Health / Mathf.Max(entity.Stats.MaxHealth, 1f));
        }
        return count > 0 ? total / count : 0f;
    }

    private void EndRound(int winner)
    {
        LastRoundWinner = winner;
        Wins.Set(winner, Wins[winner] + 1);

        if (Wins[winner] >= WinsToVictory)
        {
            Phase = GamePhase.GameOver;
            PhaseTimer = TickTimer.CreateFromSeconds(Runner, gameOverDuration);
            return;
        }

        PrepareRound(); // 증강을 고르기 전에 다음 라운드 시작 직전 상태로 (고른 증강은 그 위에 적용됨)

        // 두 팀 모두 증강을 받음. 진 팀은 미리 뽑아 둔 패배 횟수별 랭크(골드 이상), 이긴 팀은 그 바로 아래 단계
        // 어느 팀이 N번째로 지든 같은 랭크가 나오고, 진 팀이 총을 고르는 라운드에도 이긴 팀은 같은 규칙으로 받음
        int loser = 1 - winner;
        int losses = Wins[winner]; // 진 팀의 패배 수 = 이긴 팀의 승리 수
        bool gunChoice = IsLastAugment(losses); // 진 팀의 마지막 증강은 총 선택
        AugmentRank loserRank = (AugmentRank)LoserRanks[Mathf.Clamp(losses - 1, 0, WinsToVictory - 2)];
        AugmentRank winnerRank = augmentDatabase != null ? augmentDatabase.LowerRank(loserRank) : AugmentRank.Silver;
        foreach (Entity entity in Players)
        {
            if (!entity.TryGetComponent(out AugmentSelector selector)) continue;

            bool isLoser = entity.Team == loser;
            selector.OfferAugments(isLoser && gunChoice, isLoser ? loserRank : winnerRank);
        }

        Phase = GamePhase.AugmentSelect;
        PhaseTimer = TickTimer.CreateFromSeconds(Runner, augmentTimeLimit);
    }

    // 게임 종료 후 같은 방에서 다시 할 수 있도록 승수/증강을 초기화하고 로비로
    private void ReturnToLobby()
    {
        for (int i = 0; i < TeamCount; i++)
            Wins.Set(i, 0);
        Round = 0;
        LastRoundWinner = -1;
        LastRoundTimeout = false;
        EndedByLeave = false;
        roundPrepared = false;
        ChangeMap(0); // 로비는 0번 맵

        var teamIndex = new int[TeamCount];
        foreach (Entity entity in Players)
        {
            entity.ResetStats();
            if (entity.TryGetComponent(out AugmentSelector selector))
                selector.ResetAugments();
            entity.Revive(GetSpawnPosition(entity.Team, teamIndex[entity.Team]++));
        }

        Phase = GamePhase.Lobby;
    }

    // 서버 전용: 로비/이전 라운드에서 남은 총알 제거
    private void ClearBullets()
    {
        bullets.Clear();
        Runner.GetAllBehaviours(bullets);
        foreach (Bullet bullet in bullets)
        {
            if (bullet.Object != null && bullet.Object.IsValid)
                Runner.Despawn(bullet.Object);
        }
        bullets.Clear();
    }

    private bool IsAugmentSelectDone()
    {
        bool timeout = PhaseTimer.Expired(Runner);
        bool done = true;

        foreach (Entity entity in Players)
        {
            if (!entity.TryGetComponent(out AugmentSelector selector) || !selector.IsChoosing) continue;

            if (timeout)
                selector.SelectRandom();
            else
                done = false;
        }

        return done || timeout;
    }

    // 처음 들어온 플레이어가 방장. 방장이 나가면 방을 닫고 모두 내보냄
    private bool CheckHostLeft()
    {
        if (Host == PlayerRef.None)
        {
            foreach (PlayerRef player in Runner.ActivePlayers)
            {
                if (Host == PlayerRef.None || player.PlayerId < Host.PlayerId)
                    Host = player;
            }
            return false;
        }

        if (Runner.IsPlayerValid(Host)) return false;

        CloseRoom("방장이 방을 나갔습니다.");
        return true;
    }

    // 방을 만든 사람이 들어오지 않은 채로 시간이 지나면 종료
    private bool CheckEmptyRoom()
    {
        if (Host != PlayerRef.None)
        {
            emptyTime = 0f;
            return false;
        }

        emptyTime += Runner.DeltaTime;
        if (emptyTime < emptyRoomTimeout) return false;

        Debug.Log($"[Server] room {RoomCode} closed (empty)");
        ShutdownRoom();
        return true;
    }

    // 서버 전용: 클라이언트에 알리고 잠시 뒤 러너 종료 (그 사이 새 입장은 막음)
    private void CloseRoom(string message)
    {
        if (closing) return;

        closing = true;
        Runner.SessionInfo.IsOpen = false;
        closeTimer = TickTimer.CreateFromSeconds(Runner, closeDelay);
        RPC_RoomClosed(message);
        Debug.Log($"[Server] room {RoomCode} closing: {message}");
    }

    private void UpdateClosing()
    {
        bool anyPlayer = false;
        foreach (PlayerRef _ in Runner.ActivePlayers)
        {
            anyPlayer = true;
            break;
        }

        if (!anyPlayer || closeTimer.ExpiredOrNotRunning(Runner))
            ShutdownRoom();
    }

    private void ShutdownRoom()
    {
        if (shuttingDown) return;

        shuttingDown = true;
        Runner.Shutdown();
    }

    // 클라이언트: 방이 닫혔으니 스스로 나가서 메뉴로 (RoomConnection이 메뉴 씬 로드)
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_RoomClosed(string message)
    {
        if (Runner.IsServer) return;

        RoomConnection.PendingMessage = message;
        Runner.Shutdown();
    }

    // 클라이언트: 방 나가기 버튼
    public void Leave()
    {
        if (Runner.IsServer) return;
        Runner.Shutdown();
    }

    private Entity FindPlayer(PlayerRef player)
    {
        foreach (Entity entity in Players)
        {
            if (entity.Object.InputAuthority == player)
                return entity;
        }
        return null;
    }

    private int CountPlayers(int team, bool aliveOnly = false)
    {
        int count = 0;
        foreach (Entity entity in Players)
        {
            if (entity.Team != team || !entity.Object || !entity.Object.IsValid) continue; // 이번 틱에 Despawn된 캐릭터 제외
            if (aliveOnly && entity.IsDead) continue;
            count++;
        }
        return count;
    }
}
