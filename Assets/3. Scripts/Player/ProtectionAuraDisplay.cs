using Fusion;
using UnityEngine;

// 보호 상태 이펙트를 캐릭터에 켬. 모든 클라이언트에서 Render로 갱신 (무적/피격 무시 값은 동기화됨)
// - 무적 중: invincible (무적 증강, N초 무적 등)
// - 피격 무시 횟수가 남아 있음: shield (공격을 막을 때마다 횟수가 줄고, 다 쓰면 꺼짐)
// 방어막으로 공격을 막으면 방어막이 거품으로 '팡' 깨지고 "막음!"이 떠오름. 횟수가 남았으면 잠시 뒤 다시 생김
public class ProtectionAuraDisplay : NetworkBehaviour
{
    [SerializeField] private GameObject invincible; // Player 자식, 기본 비활성
    [SerializeField] private GameObject shield;     // Player 자식, 기본 비활성

    [Header("방어막 깨짐")]
    [SerializeField] private BubbleBurst shieldBurst;
    [SerializeField] private Color shieldBurstColor = new(0.6f, 0.9f, 1f, 1f);
    [SerializeField] private FloatingText blockedText;
    [SerializeField] private string blockedLabel = "막음!";
    [SerializeField] private Color blockedTextColor = new(0.6f, 0.9f, 1f, 1f);
    [SerializeField] private Vector3 blockedTextOffset = new(0f, 1.3f, 0f);
    [SerializeField] private float reformDelay = 0.35f; // 깨진 뒤 다시 생길 때까지 (횟수가 남았을 때)

    private Entity entity;
    private float reformTimer;

    public override void Spawned()
    {
        entity = GetComponent<Entity>();
        entity.BlockedVisual += OnBlocked;
        SetActive(invincible, false);
        SetActive(shield, false);
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        if (entity != null) entity.BlockedVisual -= OnBlocked;
    }

    public override void Render()
    {
        if (entity == null) return;
        if (reformTimer > 0f) reformTimer -= Time.deltaTime;

        bool alive = !entity.IsDead;
        SetActive(invincible, alive && entity.IsInvincible);
        SetActive(shield, alive && entity.TotalIgnoreHitCharges > 0 && reformTimer <= 0f);
    }

    private void OnBlocked(Entity _)
    {
        Vector3 position = transform.position;
        float size = Mathf.Max(0.5f, entity.Stats.Size);
        shieldBurst?.Play(position, shieldBurstColor, size);
        blockedText?.Play(position + blockedTextOffset * size, blockedLabel, blockedTextColor);

        // 방어막을 잠깐 끄고 (깨짐), 횟수가 남았으면 다시 켜질 때 파티클이 처음부터 다시 생기는 것처럼 보임
        reformTimer = reformDelay;
        SetActive(shield, false);
    }

    private static void SetActive(GameObject target, bool active)
    {
        if (target != null && target.activeSelf != active)
            target.SetActive(active);
    }
}
