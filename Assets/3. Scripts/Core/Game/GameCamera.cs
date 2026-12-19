using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

// 시네머신 카메라가 내 플레이어를 따라가게 하고, 맵마다 정한 범위(StageMap.CameraBounds) 밖은 보이지 않게 함
// 실제 추적은 PositionComposer, 범위 제한은 Confiner2D가 하고, 이 컴포넌트는 따라갈 대상과 범위만 바꿔 줌
// 화면 밖 플레이어는 OffscreenIndicatorUI가 화살표로 표시
public class GameCamera : MonoBehaviour
{
    [SerializeField] private GameManager game;
    [SerializeField] private CinemachineCamera cinemachineCamera;
    [SerializeField] private CinemachineConfiner2D confiner;

    private StageMap appliedMap;

    private void LateUpdate()
    {
        if (game == null || !game.Object || !game.Object.IsValid) return;

        UpdateBounds();
        UpdateTarget();
    }

    // 맵이 바뀌면 카메라 범위도 새 맵 것으로 교체
    private void UpdateBounds()
    {
        StageMap map = game.CurrentMap;
        if (map == appliedMap || confiner == null) return;

        appliedMap = map;
        confiner.BoundingShape2D = map != null ? map.CameraBounds : null;
        confiner.InvalidateBoundingShapeCache();
    }

    // 내 플레이어를 따라감. 죽으면 살아 있는 같은 팀원을 관전하다가 부활하면 다시 나를 따라감
    // 내 캐릭터가 없으면(게임 중에 들어와 관전) 살아 있는 플레이어를 따라가고, 클릭하면 다음 플레이어로 바꿈
    private void UpdateTarget()
    {
        if (cinemachineCamera == null) return;

        Transform current = cinemachineCamera.Target.TrackingTarget;
        Entity local = game.LocalPlayer;
        if (local != null)
        {
            // 죽어 있으면 살아 있는 같은 팀원을 관전, 클릭하면 다음 팀원. 살아 있는 팀원이 없으면 내 죽은 자리를 봄
            if (local.IsDead)
            {
                bool nextMate = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
                if (!nextMate && current != local.transform && IsWatchable(current)) return;

                Transform mate = FindNextSpectateTarget(current, local.Team, aliveOnly: true);
                Transform watch = mate != null ? mate : local.transform;
                if (current != watch)
                    cinemachineCamera.Target.TrackingTarget = watch;
                return;
            }

            if (current != local.transform)
                cinemachineCamera.Target.TrackingTarget = local.transform;
            return;
        }

        bool next = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        if (!next && IsWatchable(current)) return;

        Transform target = FindNextSpectateTarget(current);
        if (target != null)
            cinemachineCamera.Target.TrackingTarget = target;
    }

    private static bool IsWatchable(Transform target)
    {
        if (target == null || !target.TryGetComponent(out Entity entity)) return false;
        return entity.Object && entity.Object.IsValid && !entity.IsDead;
    }

    // current 다음 순서의 살아 있는 플레이어 (aliveOnly가 아니면, 없을 때 죽은 플레이어라도)
    // team이 0 이상이면 그 팀 플레이어만 고름
    private Transform FindNextSpectateTarget(Transform current, int team = -1, bool aliveOnly = false)
    {
        IReadOnlyList<Entity> players = game.Players;
        int count = players.Count;
        if (count == 0) return null;

        int start = 0;
        for (int i = 0; i < count; i++)
        {
            if (players[i] != null && players[i].transform == current)
            {
                start = i + 1;
                break;
            }
        }

        Transform fallback = null;
        for (int n = 0; n < count; n++)
        {
            Entity entity = players[(start + n) % count];
            if (entity == null || !entity.Object || !entity.Object.IsValid) continue;
            if (team >= 0 && entity.Team != team) continue;
            if (!entity.IsDead) return entity.transform;
            if (!aliveOnly && fallback == null) fallback = entity.transform;
        }
        return fallback;
    }
}
