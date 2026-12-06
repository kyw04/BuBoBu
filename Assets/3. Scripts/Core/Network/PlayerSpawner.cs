using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;

namespace PangPangShotNetwork
{
    // 서버 전용: 들어온 플레이어의 캐릭터 생성/정리
    // - 대기실이면 바로 캐릭터를 만듦
    // - 게임 중에 처음 들어온 플레이어는 관전자로 두고, 대기실로 돌아가면 캐릭터를 만듦
    // - 게임 중에 나간 플레이어의 캐릭터는 남겨 두고, 같은 클라이언트가 다시 들어오면 그 캐릭터를 돌려줌
    public class PlayerSpawner : SimulationBehaviour, IPlayerJoined, IPlayerLeft
    {
        [SerializeField] private NetworkPrefabRef playerPrefab;
        [SerializeField] private Vector3 spawnPosition = new(0f, -1.6f, 0f);

        private readonly Dictionary<PlayerRef, NetworkObject> spawnedPlayers = new();
        private readonly Dictionary<PlayerRef, Guid> clientIds = new();
        private readonly Dictionary<Guid, NetworkObject> disconnectedPlayers = new(); // 게임 중에 나가서 돌아오길 기다리는 캐릭터
        private readonly HashSet<PlayerRef> spectators = new();
        private readonly List<PlayerRef> spawnBuffer = new();

        public NetworkPrefabRef PlayerPrefab => playerPrefab; // 테스트 더미 생성용
        public int DisconnectedCount => disconnectedPlayers.Count;

        // 이 러너의 PlayerSpawner (GameManager가 재접속 대기 처리에 사용)
        public static PlayerSpawner Get(NetworkRunner runner)
            => runner != null ? runner.GetComponentInChildren<PlayerSpawner>() : null;

        // 게임 씬이 로드되기 전에 들어온 플레이어는 PlayerJoined 때 GameManager가 없어 만들지 못하므로 여기서 마저 만듦
        // (테스트용 호스트 모드에서 호스트 자신과 먼저 접속한 클라이언트가 이 경우)
        // 관전자는 대기실로 돌아오면 캐릭터를 만듦
        public override void FixedUpdateNetwork()
        {
            if (!Runner.IsServer) return;
            GameManager game = GameManager.Get(Runner);
            if (game == null) return;

            spawnBuffer.Clear();
            foreach (PlayerRef player in Runner.ActivePlayers)
            {
                if (!spawnedPlayers.ContainsKey(player))
                    spawnBuffer.Add(player);
            }

            foreach (PlayerRef player in spawnBuffer)
            {
                if (spectators.Contains(player))
                {
                    if (game.Phase != GamePhase.Lobby) continue;
                    spectators.Remove(player);
                }
                PlayerJoined(player);
            }
        }

        public void PlayerJoined(PlayerRef player)
        {
            if (!Runner.IsServer || spawnedPlayers.ContainsKey(player) || spectators.Contains(player)) return;

            // 로비 러너처럼 게임 씬이 없는 러너에서는 플레이어를 만들지 않음
            GameManager gameManager = GameManager.Get(Runner);
            if (gameManager == null) return;

            byte[] token = Runner.GetPlayerConnectionToken(player);
            Guid clientId = PlayerNameRules.ClientIdFromToken(token);
            if (clientId != Guid.Empty)
                clientIds[player] = clientId;

            // 게임 중에 나갔던 클라이언트가 돌아옴 → 남겨 둔 캐릭터를 다시 조종하게 함
            if (clientId != Guid.Empty && disconnectedPlayers.TryGetValue(clientId, out NetworkObject waiting))
            {
                disconnectedPlayers.Remove(clientId);
                if (waiting)
                {
                    waiting.AssignInputAuthority(player);
                    spawnedPlayers[player] = waiting;
                    Debug.Log($"[Server] {player} rejoined room {gameManager.RoomCode}");
                    return;
                }
            }

            // 게임이 이미 진행 중이면 관전. 대기실로 돌아가면 FixedUpdateNetwork에서 캐릭터를 만듦
            if (gameManager.Phase != GamePhase.Lobby)
            {
                spectators.Add(player);
                Debug.Log($"[Server] {player} joined room {gameManager.RoomCode} as a spectator");
                return;
            }

            int team = gameManager.GetTeamForNewPlayer();
            Vector3 position = gameManager.GetSpawnPosition(team, player.PlayerId);

            // 클라이언트가 접속할 때 보낸 이름 (비어 있으면 플레이어NNN)
            string playerName = PlayerNameRules.FromToken(token);
            if (playerName.Length == 0)
                playerName = PlayerNameRules.RandomName();

            NetworkObject playerObject = Runner.Spawn(playerPrefab, position, Quaternion.identity, player,
                (_, obj) =>
                {
                    var entity = obj.GetComponent<Entity>();
                    entity.Team = team;
                    entity.PlayerName = playerName;
                });
            spawnedPlayers[player] = playerObject;
        }

        public void PlayerLeft(PlayerRef player)
        {
            if (!Runner.IsServer) return;

            spectators.Remove(player);
            clientIds.TryGetValue(player, out Guid clientId);
            clientIds.Remove(player);
            if (!spawnedPlayers.TryGetValue(player, out NetworkObject playerObject)) return;
            spawnedPlayers.Remove(player);
            if (!playerObject) return; // 이미 Despawn된 경우

            // 게임 중에 나가면 캐릭터를 남겨 두고 돌아오길 기다림 (GameManager가 시간 제한/바로 끝내기 처리)
            GameManager game = GameManager.Get(Runner);
            if (game != null && game.IsInMatch && clientId != Guid.Empty)
            {
                playerObject.AssignInputAuthority(PlayerRef.None);
                disconnectedPlayers[clientId] = playerObject;
                game.OnPlayerDisconnected();
                return;
            }

            Runner.Despawn(playerObject);
        }

        // 서버 전용: 돌아오지 않은 플레이어의 캐릭터를 모두 제거
        public void RemoveDisconnectedPlayers()
        {
            foreach (NetworkObject playerObject in disconnectedPlayers.Values)
            {
                if (playerObject) Runner.Despawn(playerObject);
            }
            disconnectedPlayers.Clear();
        }
    }
}
