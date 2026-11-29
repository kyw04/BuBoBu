using System;
using System.Collections.Generic;
using Fusion;
using Fusion.Sockets;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PangPangShotNetwork
{
    public class PlayerInputHandler : MonoBehaviour, INetworkRunnerCallbacks
    {
        private PlayerInputAction actions;

        private void Awake()
        {
            actions = new PlayerInputAction();
            actions.Player.Enable();
        }

        private void OnDestroy()
        {
            actions.Player.Disable();
            actions.Dispose();
        }

        public void OnInput(NetworkRunner runner, NetworkInput input)
        {
            var data = new NetworkInputData
            {
                Move = actions.Player.Move.ReadValue<Vector2>(),
                AimPoint = ReadAimPoint()
            };
            data.Buttons.Set(NetworkInputData.JumpButton, actions.Player.Jump.IsPressed());
            data.Buttons.Set(NetworkInputData.AttackButton, ReadAttack());
            data.Buttons.Set(NetworkInputData.ReloadButton, actions.Player.Reload.IsPressed());

            input.Set(data);
        }

        // UI 버튼(카드, 로비 버튼 등)을 누를 때는 공격으로 치지 않음
        // 버튼 위에서 누르기 시작했으면 손을 뗄 때까지 계속 막음 (누른 채로 버튼 밖으로 끌어도 안 나감)
        private bool ReadAttack()
        {
            bool pressed = actions.Player.Attack.IsPressed();
            if (pressed && !attackWasPressed) // 이번에 막 누름 (OnInput은 틱마다 불려서 직접 비교)
                attackBlocked = IsPointerOverButton();
            attackWasPressed = pressed;
            return pressed && !attackBlocked;
        }

        private bool attackWasPressed;
        private bool attackBlocked;
        private readonly List<RaycastResult> uiHits = new();

        private bool IsPointerOverButton()
        {
            EventSystem eventSystem = EventSystem.current;
            if (eventSystem == null) return false;

            var pointer = new PointerEventData(eventSystem) { position = actions.Player.MousePosition.ReadValue<Vector2>() };
            uiHits.Clear();
            eventSystem.RaycastAll(pointer, uiHits);
            // 맨 위에 맞은 UI가 버튼(Selectable)일 때만 막음. 체력바·증강 칸 같은 표시용 UI 위에서는 그대로 쏨
            return uiHits.Count > 0 && uiHits[0].gameObject.GetComponentInParent<Selectable>() != null;
        }

        private Vector2 ReadAimPoint()
        {
            Camera cam = Camera.main;
            if (cam == null)
                return Vector2.zero;

            Vector3 screen = actions.Player.MousePosition.ReadValue<Vector2>();
            screen.z = -cam.transform.position.z;
            
            return cam.ScreenToWorldPoint(screen);
        }

        public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
        public void OnConnectedToServer(NetworkRunner runner) { }
        public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason) { }
        public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
        public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason) { }
        public void OnUserSimulationMessage(NetworkRunner runner, SimulationMessagePtr message) { }
        public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList) { }
        public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
        public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }
        public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ArraySegment<byte> data) { }
        public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }
        public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnPlayerJoined(NetworkRunner runner, PlayerRef player) { }
        public void OnPlayerLeft(NetworkRunner runner, PlayerRef player) { }
        public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason) { }
        public void OnSceneLoadDone(NetworkRunner runner) { }
        public void OnSceneLoadStart(NetworkRunner runner) { }
    }
}
