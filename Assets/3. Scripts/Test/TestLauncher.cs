using System.Collections.Generic;
using System.Threading.Tasks;
using Fusion;
using PangPangShotNetwork;
using Player;
using UnityEngine;
using UnityEngine.InputSystem;

// 테스트 씬(TestHost)에 배치. 데디 서버 없이 에디터에서 바로 게임 씬을 띄움
// 메인 에디터가 호스트(서버 + 플레이어)가 되고, Multiplayer Play Mode 가상 플레이어는 같은 세션에 클라이언트로 들어옴
// 호스트 화면에는 F1로 여닫는 테스트 패널이 뜸 (더미 추가, 게임 시작, 증강 바로 받기 등)
public class TestLauncher : MonoBehaviour
{
    private const int GameSceneIndex = 2; // "3. Game"
    private const int MaxPlayers = 8;

    [SerializeField] private NetworkRunner hostRunnerPrefab;   // 서버용 러너 (PlayerSpawner가 붙어 있음)
    [SerializeField] private NetworkRunner clientRunnerPrefab; // 클라이언트용 러너 (PlayerInputHandler가 붙어 있음)
    [SerializeField] private string sessionName;  // 비우면 PC마다 고정된 이름 (다른 사람 테스트와 안 섞이게)
    [SerializeField] private string playerName;   // 비우면 플레이어NNN
    [SerializeField] private bool dummiesAutoSelect = true; // 더미가 증강 선택 차례면 바로 무작위로 고름
    [SerializeField] private bool dummiesAttack;            // 더미가 가장 가까운 살아 있는 적을 조준해 계속 쏨

    private NetworkRunner runner;
    private string session;
    private string status;
    private bool showPanel = true;
    private Vector2 augmentScroll;
    private Vector2 acquiredScroll;
    private readonly List<NetworkObject> dummies = new();

    private GameManager Game => runner != null ? GameManager.Get(runner) : null;
    private bool IsHostReady => runner != null && runner.IsRunning && runner.IsServer && Game != null;

    private async void Start()
    {
        DontDestroyOnLoad(gameObject); // 게임 씬으로 넘어가도 패널 유지

        session = string.IsNullOrWhiteSpace(sessionName) ? DefaultSessionName() : sessionName.Trim();

        // 메인 에디터는 항상 호스트, 가상 플레이어는 클라이언트 (먼저 켜진 쪽이 호스트가 되면 패널이 엉뚱한 창에 뜸)
        bool host = !IsVirtualPlayer();
        string nickname = PlayerNameRules.OrRandom(playerName);

        LoadMissingRunnerPrefabs();
        NetworkRunner runnerPrefab = host ? hostRunnerPrefab : clientRunnerPrefab;
        if (runnerPrefab == null)
        {
            status = $"{(host ? "hostRunnerPrefab" : "clientRunnerPrefab")}이 비어 있습니다.";
            Debug.LogError($"[Test] {status}");
            return;
        }

        for (int attempt = 1; ; attempt++)
        {
            status = host ? $"{session} 호스트 시작 중..." : $"{session} 호스트를 기다리는 중... ({attempt})";

            // 호스트는 서버 러너에 입력만 추가해서 서버 + 플레이어로 동작
            runner = Instantiate(runnerPrefab);
            runner.name = "Test Runner";
            runner.ProvideInput = true;
            if (!runner.TryGetComponent(out PlayerInputHandler input))
                input = runner.gameObject.AddComponent<PlayerInputHandler>();
            runner.AddCallbacks(input);

            var result = await runner.StartGame(new StartGameArgs
            {
                GameMode = host ? GameMode.Host : GameMode.Client,
                SessionName = session,
                PlayerCount = MaxPlayers,
                IsVisible = false,
                ConnectionToken = PlayerNameRules.ToToken(nickname),
                Scene = host ? SceneRef.FromIndex(GameSceneIndex) : default,
                SceneManager = runner.GetComponent<NetworkSceneManagerDefault>(),
                ObjectProvider = runner.GetComponent<NetworkObjectPool>(),
            });

            if (this == null) return;
            if (result.Ok)
            {
                status = $"{session} ({(host ? "호스트" : "클라이언트")})";
                return;
            }

            if (runner != null)
                Destroy(runner.gameObject);
            runner = null;

            // 클라이언트는 호스트가 아직 안 켜졌을 수 있으니 잠시 뒤 다시 시도
            if (host || attempt >= 30)
            {
                status = $"접속 실패: {result.ShutdownReason}";
                Debug.LogError($"[Test] {status}");
                return;
            }

            await Task.Delay(2000);
            if (this == null) return;
        }
    }

    // 가상 플레이어 에디터는 씬을 미리 열어 둔 상태라, 메인 에디터에서 필드를 지정해도 예전 씬(필드가 빈 상태)으로 실행될 수 있음
    // 그래서 비어 있으면 에디터에서 경로로 직접 불러옴
    private void LoadMissingRunnerPrefabs()
    {
#if UNITY_EDITOR
        if (hostRunnerPrefab == null)
            hostRunnerPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<NetworkRunner>("Assets/2. Prefabs/Network/Sever_NetworkRunner.prefab");
        if (clientRunnerPrefab == null)
            clientRunnerPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<NetworkRunner>("Assets/2. Prefabs/Network/Client_NetworkRunner.prefab");
#endif
    }

    // Multiplayer Play Mode 가상 플레이어는 Library/VP 아래 복제 프로젝트에서 실행됨
    private static bool IsVirtualPlayer()
        => Application.dataPath.Replace('\\', '/').Contains("/Library/VP/");

    private void OnDestroy()
    {
        if (runner != null)
            runner.Shutdown();
    }

    // 같은 PC에서 실행한 에디터/가상 플레이어끼리는 같은 이름이 나옴
    // string.GetHashCode는 프로세스마다 달라질 수 있어서 직접 계산 (FNV-1a)
    private static string DefaultSessionName()
    {
        uint hash = 2166136261;
        foreach (char c in SystemInfo.deviceUniqueIdentifier)
            hash = (hash ^ c) * 16777619;
        return $"TEST-{hash:X8}";
    }

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame)
            showPanel = !showPanel;

        if (dummiesAutoSelect && IsHostReady)
            AutoSelectDummies();
    }

    // ---------- 테스트 기능 (호스트 전용) ----------

    // 입력 권한이 없는 플레이어를 만들어 가만히 서 있는 상대로 사용. 팀 인원에 포함되므로 혼자서도 게임 시작 가능
    private void SpawnDummy(int team)
    {
        GameManager game = Game;
        var spawner = FindAnyObjectByType<PlayerSpawner>();
        if (game == null || spawner == null || !spawner.PlayerPrefab.IsValid) return;

        int number = dummies.Count + 1;
        Vector3 position = game.GetSpawnPosition(team, number);
        NetworkObject dummy = runner.Spawn(spawner.PlayerPrefab, position, Quaternion.identity, PlayerRef.None,
            (_, obj) =>
            {
                var entity = obj.GetComponent<Entity>();
                entity.Team = team;
                entity.PlayerName = $"더미{number}";
            });

        if (dummy == null) return;
        dummies.Add(dummy);

        // 입력 권한이 없으니 서버가 대신 입력을 넣음. 공격 토글이 꺼져 있으면 입력 없음(가만히 서 있음)
        var entity = dummy.GetComponent<Entity>();
        if (dummy.TryGetComponent(out PlayerInputReader reader))
            reader.ServerInputOverride = () => DummyInput(entity);
    }

    // 가장 가까운 살아 있는 적을 조준하고 공격 버튼을 누르고 있는 입력. 적이 없으면 입력 없음
    private NetworkInputData? DummyInput(Entity dummy)
    {
        if (!dummiesAttack || dummy == null) return null;

        GameManager game = Game;
        if (game == null) return null;

        Entity target = null;
        float best = float.MaxValue;
        foreach (Entity entity in game.Players)
        {
            if (entity == null || entity == dummy || entity.Team == dummy.Team) continue;
            if (!entity.Object || !entity.Object.IsValid || entity.IsDead) continue;

            float distance = ((Vector2)(entity.transform.position - dummy.transform.position)).sqrMagnitude;
            if (distance < best)
            {
                best = distance;
                target = entity;
            }
        }
        if (target == null) return null;

        var data = new NetworkInputData { AimPoint = target.transform.position };
        data.Buttons.Set(NetworkInputData.AttackButton, true);
        return data;
    }

    private void RemoveDummies()
    {
        foreach (NetworkObject dummy in dummies)
        {
            if (dummy != null && dummy.IsValid)
                runner.Despawn(dummy);
        }
        dummies.Clear();
    }

    private void AutoSelectDummies()
    {
        foreach (NetworkObject dummy in dummies)
        {
            if (dummy != null && dummy.IsValid && dummy.TryGetComponent(out AugmentSelector selector) && selector.IsChoosing)
                selector.SelectRandom();
        }
    }

    private Entity FindLocalPlayer()
    {
        GameManager game = Game;
        if (game == null) return null;

        foreach (Entity entity in game.Players)
        {
            if (entity.Object.HasInputAuthority)
                return entity;
        }
        return null;
    }

    private static void Heal(Entity entity)
    {
        if (entity.IsDead)
        {
            entity.Revive(entity.transform.position);
            return;
        }
        entity.Stats.AddBonusStat(PlayerStatType.Health, entity.Stats.MaxHealth - entity.Stats.Health);
    }

    private static void ResetAugments(Entity entity)
    {
        entity.ResetStats();
        if (entity.TryGetComponent(out AugmentSelector selector))
            selector.ResetAugments();
        Heal(entity);
    }

    // ---------- 패널 ----------

    private void OnGUI()
    {
        if (!showPanel)
        {
            GUI.Label(new Rect(10, 10, 300, 22), "[F1] 테스트 패널");
            return;
        }

        GUILayout.BeginArea(new Rect(10, 10, 360, Screen.height - 20), GUI.skin.box);
        GUILayout.Label($"테스트 · {status}   [F1 닫기]");

        GameManager game = Game;
        if (game != null)
            GUILayout.Label($"단계: {game.Phase}  라운드: {game.Round}  승: {game.GetWins(0)} : {game.GetWins(1)}");

        if (!IsHostReady)
        {
            GUILayout.Label(runner != null && runner.IsRunning && !runner.IsServer
                ? "테스트 기능은 호스트 화면에서만 쓸 수 있습니다."
                : "준비 중...");
            GUILayout.EndArea();
            return;
        }

        DrawGameSection(game);
        DrawPlayerSection(FindLocalPlayer());
        GUILayout.EndArea();
    }

    private void DrawGameSection(GameManager game)
    {
        GUILayout.Space(6);
        GUILayout.Label($"더미 ({dummies.Count}명)");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("팀1에 추가")) SpawnDummy(0);
        if (GUILayout.Button("팀2에 추가")) SpawnDummy(1);
        if (GUILayout.Button("모두 제거")) RemoveDummies();
        GUILayout.EndHorizontal();
        dummiesAutoSelect = GUILayout.Toggle(dummiesAutoSelect, "더미는 증강을 바로 무작위로 고름");
        dummiesAttack = GUILayout.Toggle(dummiesAttack, "더미가 가장 가까운 적을 공격함");

        GUI.enabled = game.CanStart;
        if (GUILayout.Button(game.CanStart ? "게임 시작" : "게임 시작 (로비에서 팀마다 1명 이상 필요)"))
            game.RPC_StartGame();
        GUI.enabled = true;
    }

    // 얻은 증강 목록. 같은 증강을 여러 번 얻었으면 xN으로 묶어서 표시
    private void DrawAcquiredAugments(AugmentSelector selector)
    {
        int count = selector.AcquiredCount;
        GUILayout.Label($"얻은 증강 ({count}개)");
        if (count == 0) return;

        var stacks = new Dictionary<AugmentData, int>();
        var order = new List<AugmentData>();
        for (int i = 0; i < count; i++)
        {
            AugmentData augment = selector.GetAcquired(i);
            if (augment == null) continue;
            if (stacks.TryGetValue(augment, out int n)) stacks[augment] = n + 1;
            else { stacks[augment] = 1; order.Add(augment); }
        }

        AugmentDatabase database = selector.Database;
        acquiredScroll = GUILayout.BeginScrollView(acquiredScroll, GUILayout.MaxHeight(120));
        foreach (AugmentData augment in order)
        {
            string rank = database != null && database.TryGetRankSetting(augment.Rank, out AugmentRankSetting setting)
                ? setting.displayName
                : augment.Rank.ToString();
            string stack = stacks[augment] > 1 ? $" x{stacks[augment]}" : "";
            GUILayout.Label($"· [{rank}] {augment.DisplayName}{stack} - {augment.Description}");
        }
        GUILayout.EndScrollView();
    }

    private void DrawPlayerSection(Entity player)
    {
        GUILayout.Space(6);
        if (player == null)
        {
            GUILayout.Label("내 플레이어를 찾는 중...");
            return;
        }

        GUILayout.Label($"내 플레이어  체력 {player.Stats.Health:0}/{player.Stats.MaxHealth:0}  피격 무시 {player.TotalIgnoreHitCharges}");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("체력 회복")) Heal(player);
        if (GUILayout.Button("피격 무시 +10")) player.AddIgnoreHit(10, roundOnly: false);
        GUILayout.EndHorizontal();

        if (!player.TryGetComponent(out AugmentSelector selector)) return;

        DrawAcquiredAugments(selector);

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("증강 선택 열기")) selector.OfferAugments();
        if (GUILayout.Button("총 선택 열기")) selector.OfferAugments(gunChoice: true);
        if (GUILayout.Button("증강 초기화")) ResetAugments(player);
        GUILayout.EndHorizontal();

        AugmentDatabase database = selector.Database;
        if (database == null) return;

        GUILayout.Label("증강 바로 받기 (누르면 즉시 획득)");
        augmentScroll = GUILayout.BeginScrollView(augmentScroll);
        for (int i = 0; i < database.Count; i++)
        {
            AugmentData augment = database.Get(i);
            if (augment == null) continue;

            string rank = database.TryGetRankSetting(augment.Rank, out AugmentRankSetting setting)
                ? setting.displayName
                : augment.Rank.ToString();
            if (GUILayout.Button($"[{rank}] {augment.DisplayName} - {augment.Description}"))
                selector.GrantAugment(i);
        }
        GUILayout.EndScrollView();
    }
}
