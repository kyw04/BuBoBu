using Unity.Cinemachine;
using UnityEngine;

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

    // 내 플레이어를 따라감. 죽어 있어도 그 자리를 보다가 부활하면 다시 따라감 (같은 오브젝트라 대상은 그대로)
    private void UpdateTarget()
    {
        if (cinemachineCamera == null || cinemachineCamera.Target.TrackingTarget != null) return;

        foreach (Entity entity in game.Players)
        {
            if (entity != null && entity.Object && entity.Object.IsValid && entity.Object.HasInputAuthority)
            {
                cinemachineCamera.Target.TrackingTarget = entity.transform;
                return;
            }
        }
    }
}
