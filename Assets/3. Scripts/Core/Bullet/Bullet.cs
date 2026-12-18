using Fusion;
using UnityEngine;

// 총알 속성. 이 총알을 가진 사람 발밑에 같은 속성 이펙트가 표시됨 (BulletAuraDisplay)
public enum BulletAura
{
    None,
    Ice,
    Lightning,
    Dark
}

public class Bullet : NetworkBehaviour, IAttacker, IPoolable
{
    [Networked] private BulletStats Stats { get; set; }

    public Entity Owner { get; private set; }
    public float Damage { get; private set; }

    // 서버 전용: 어떤 총알인지 (증강 조건용)
    public int ShotNumber { get; private set; }     // 총을 쏜 횟수 중 몇 번째 발사인지 (1부터)
    public int MagazineIndex { get; private set; }  // 탄창에서 몇 번째 총알인지 (1부터)
    public bool IsLastInMagazine { get; private set; }
    
    [Networked] private Vector2 Direction { get; set; }
    [Networked] private TickTimer InvincibilityTimer { get; set; }
    [Networked] private TickTimer LifeTimer { get; set; }
    [Networked] private float Speed { get; set; }         // Speed 스탯 (처음 속도)
    [Networked] private float CurrentSpeed { get; set; }  // 감속이 적용된 지금 속도
    [Networked] private float Deceleration { get; set; }  // 초당 속도 감소량
    [Networked] private float MinSpeed { get; set; }
    [Networked] private float Range { get; set; }
    [Networked] private float UpRange { get; set; }
    [Networked] private float Traveled { get; set; }      // 앞으로 날아간 거리 (Range가 되면 위로 뜨기 시작)
    [Networked] private float UpTraveled { get; set; }    // 위로 뜬 거리 (UpRange가 되면 멈춤)
    [Networked] private float Scale { get; set; } // 총알 Size 스탯 x 쏜 플레이어의 BulletSize
    [Networked] private int SpawnTick { get; set; } // 스탯이 바뀌었을 때 남은 수명/사거리를 다시 계산하는 기준
    
    [Networked] private Color TintColor { get; set; } // 쏜 플레이어의 팀 색 (클라이언트는 Owner를 모르므로 동기화)
    [Networked] public int OwnerTeam { get; private set; } // 쏜 플레이어의 팀 (클라이언트도 거품 밟기 점프를 예측할 수 있도록 동기화)

    [Networked] public NetworkBool IsDead { get; private set; }
    [Networked] private NetworkBool WasStepped { get; set; } // 밟혀서 터졌는지 (밟기 연출용)
    [Networked] private TickTimer DeathTimer { get; set; }
    
    [SerializeField] private Animator animator;
    [SerializeField] private SpriteRenderer[] tintRenderers; // 팀 색을 입힐 렌더러 (Tint)
    [SerializeField] private float deathDuration = 0.3f; // 터지는 애니메이션 길이
    // 바로 아래로 쏠 때의 속도 배율. 수평은 1배, 아래로 기울수록 이 값에 가까워짐 (위로 쏠 때는 1배)
    [SerializeField, UnityEngine.Range(0f, 1f)] private float downwardSpeedMultiplier = 0.75f;
    [SerializeField] private EffectData spawnEffect;
    [SerializeField] private EffectData deathEffect; // 피격·수명 종료 등으로 터질 때
    [SerializeField] private EffectData stepEffect;  // 플레이어가 밟아서 터질 때 (deathEffect와 함께 재생)

    [Header("Element")]
    [SerializeField] private BulletAura aura = BulletAura.None;
    [SerializeField, Min(0f)] private float slowAmount;        // 맞은 상대 이동속도 감소량 (0이면 없음)
    [SerializeField, Min(0f)] private float slowSeconds;
    [SerializeField, Min(0f)] private float stunSeconds;       // 맞은 상대 스턴 시간 (0이면 없음)
    [SerializeField, Min(0f)] private float wallPierceSeconds; // 쏜 뒤 이 시간 동안 벽(Block)에 닿아도 터지지 않음

    public BulletAura Aura => aura;

    private ChangeDetector changes;
    private NetworkRunner runner; // onBeforeSpawned 안에서는 Runner가 아직 없을 수 있어서 따로 보관
    private float ownerBulletSize = 1f; // 서버 전용: 쏜 순간의 플레이어 BulletSize
    private Vector3 baseScale;
    private bool baseScaleSaved;

    public override void Spawned()
    {
        changes = GetChangeDetector(ChangeDetector.Source.SimulationState);
        // 클라이언트도 총알 이동을 예측 시뮬레이션함. 내 캐릭터(예측 시점)와 같은 시점의 위치에 있어야
        // 거품 밟기 점프를 서버와 같은 틱에 예측할 수 있음. 이동은 동기화된 값만으로 계산되므로 서버와 결과가 같음
        if (!HasStateAuthority)
            Runner.SetIsSimulated(Object, true);
        ApplyScale();
        ApplyTint(); // 풀에서 재사용돼도 이번 총알의 색으로 바로 맞춤
        spawnEffect.Play(transform.position);
    }

    // 풀로 돌아갈 때 로컬 상태 정리 (네트워크 상태는 다음 Initialize에서 다시 설정됨)
    public void OnReturnToPool()
    {
        Owner = null;
        Damage = 0f;
        ShotNumber = 0;
        MagazineIndex = 0;
        IsLastInMagazine = false;
        if (animator != null)
            animator.Rebind();
    }

    public void Initialize(Entity owner, NetworkRunner runner, Vector2 direction,
        int shotNumber = 0, int magazineIndex = 0, bool isLastInMagazine = false)
    {
        if (Stats == null)
            Stats = GetComponent<BulletStats>();
        Stats.ResetBonuses(); // 풀에서 재사용될 때 이전 총알에 적용된 증강 스탯 제거
        if (owner.Gun != null)
            Stats.CopyBonusesFrom(owner.Gun.BulletStats); // 증강으로 총에 쌓인 총알 스탯 보너스(사거리 등)를 적용

        this.runner = runner;
        Owner = owner;
        Damage = owner.Damage;
        ownerBulletSize = owner.Stats.BulletSize;
        Player.PlayerColorTag colorTag = owner.GetComponentInChildren<Player.PlayerColorTag>();
        TintColor = colorTag != null ? colorTag.GetTeamColor(owner.Team) : Color.white;
        OwnerTeam = owner.Team;
        Direction = direction;
        ShotNumber = shotNumber;
        MagazineIndex = magazineIndex;
        IsLastInMagazine = isLastInMagazine;
        SpawnTick = runner.Tick;
        InvincibilityTimer = TickTimer.CreateFromSeconds(runner, 0.1f);
        Speed = 0f; // RefreshStats가 처음 속도를 그대로 CurrentSpeed로 쓰도록
        CurrentSpeed = 0f;
        Traveled = 0f;
        UpTraveled = 0f;
        RefreshStats();
    }

    // 서버 전용: 이 총알 하나에만 스탯 보너스 적용 (증강 효과용). 적용 후 RefreshStats 호출 필요
    public void AddStat(BulletStatType type, float value, ModifierType modifierType)
    {
        if (modifierType == ModifierType.Flat) Stats.AddBonusStat(type, value);
        else Stats.AddMultiplierBonus(type, value / 100f); // Percent: 50 = +50%
    }

    // 서버 전용: 이 총알의 데미지를 percent%만큼 변경 (50 = +50%, -20 = -20%)
    public void AddDamagePercent(float percent)
    {
        Damage = Mathf.Max(0f, Damage * (1f + percent / 100f));
    }

    // 현재 스탯으로 속도/사거리/수명을 다시 계산. 날아가는 중이면 이미 간 거리와 지난 시간은 그대로 두고 남은 부분만 다시 맞춤
    public void RefreshStats()
    {
        float newSpeed = Mathf.Max(0f, Stats.GetStat(BulletStatType.Speed)) * DirectionSpeedMultiplier;
        CurrentSpeed = Mathf.Max(0f, CurrentSpeed + (newSpeed - Speed)); // 날아가는 중에 속도 스탯이 바뀌면 바뀐 만큼만 더함
        Speed = newSpeed;
        Deceleration = Mathf.Max(0f, Stats.GetStat(BulletStatType.Deceleration));
        MinSpeed = Mathf.Max(0f, Stats.GetStat(BulletStatType.MinSpeed));
        Range = Stats.GetStat(BulletStatType.Range);
        UpRange = Stats.GetStat(BulletStatType.UpRange);
        Scale = Mathf.Max(0.1f, Stats.GetStat(BulletStatType.Size) * ownerBulletSize);
        ApplyScale();

        float elapsed = (runner.Tick - SpawnTick) * runner.DeltaTime;
        // 사거리 증강이나 감속 때문에 끝까지 날아가는(앞으로 + 위로) 시간이 수명보다 길어지면 그만큼 수명을 늘림
        float remainingLife = Mathf.Max(Stats.GetStat(BulletStatType.LifTime) - elapsed, RemainingTravelTime());
        LifeTimer = CreateTimer(remainingLife);
    }

    // 쏜 방향에 따른 속도 배율. 아래 성분만큼 downwardSpeedMultiplier 쪽으로 줄어듦 (수평 1배 → 바로 아래 0.75배)
    private float DirectionSpeedMultiplier
        => Mathf.Lerp(1f, downwardSpeedMultiplier, Mathf.Clamp01(-Direction.normalized.y));

    // 감속해도 이 속도 밑으로는 느려지지 않음. 처음 속도가 최소 속도보다 느리면 처음 속도 유지
    private float SpeedFloor => Mathf.Min(MinSpeed, Speed);

    // 남은 거리(앞으로 + 위로)를 다 가는 데 걸리는 시간. 최소 속도가 0이라 끝까지 못 가면 0 (수명을 늘리지 않음)
    private float RemainingTravelTime()
    {
        float distance = Mathf.Max(0f, Range - Traveled) + Mathf.Max(0f, UpRange - UpTraveled);
        float v = CurrentSpeed;
        float floor = SpeedFloor;
        if (distance <= 0f || v <= 0f) return 0f;
        if (Deceleration <= 0f || v <= floor) return distance / v;

        float slowTime = (v - floor) / Deceleration;          // 최소 속도까지 느려지는 시간
        float slowDistance = (v + floor) * 0.5f * slowTime;   // 그동안 가는 거리
        if (distance <= slowDistance)
            return (v - Mathf.Sqrt(Mathf.Max(0f, v * v - 2f * Deceleration * distance))) / Deceleration;
        return floor > 0f ? slowTime + (distance - slowDistance) / floor : 0f;
    }

    private void ApplyScale()
    {
        // 풀에서 재사용되면 이전 크기가 남아 있으므로 처음 크기를 한 번만 저장해 둠
        if (!baseScaleSaved)
        {
            baseScale = transform.localScale;
            baseScaleSaved = true;
        }
        transform.localScale = baseScale * (Scale > 0f ? Scale : 1f);
    }

    private void ApplyTint()
    {
        if (tintRenderers == null) return;
        Color color = TintColor;
        if (color.a <= 0f) return; // 아직 동기화 전 (기본값 0)이면 프리팹 색 유지
        foreach (SpriteRenderer tint in tintRenderers)
        {
            if (tint != null)
                tint.color = color;
        }
    }

    private TickTimer CreateTimer(float seconds)
        => TickTimer.CreateFromSeconds(runner, Mathf.Max(seconds, runner.DeltaTime));
    
    public void Die()
    {
        if (!HasStateAuthority || IsDead) return;
        IsDead = true;
        DeathTimer = TickTimer.CreateFromSeconds(Runner, deathDuration);
        OnDeathStart();
    }

    protected virtual void OnDeathStart() { }

    protected virtual void OnDeathEnd()
    {
        Runner.Despawn(Object);
    }

    protected virtual void OnDeathVisual()
    {
        if (animator != null)
            animator.SetTrigger("Pop");
        deathEffect.Play(transform.position);
        if (WasStepped)
            stepEffect.Play(transform.position);
    }

    public override void Render()
    {
        ApplyScale();
        foreach (var change in changes.DetectChanges(this))
        {
            switch (change)
            {
                case nameof(IsDead) when IsDead:
                    OnDeathVisual();
                    break;
                case nameof(TintColor):
                    ApplyTint();
                    break;
            }
        }
    }

    public override void FixedUpdateNetwork()
    {
        if (IsDead)
        {
            if (HasStateAuthority && DeathTimer.Expired(Runner))
                OnDeathEnd();
            return;
        }

        // 나간 플레이어를 기다리는 동안(게임 일시 정지)에는 총알도 멈춤
        GameManager game = GameManager.Get(Runner);
        if (game != null && game.WaitingReconnect)
            return;

        if (LifeTimer.Expired(Runner))
        {
            Die();
            return;
        }

        // 앞으로 Range만큼 → 위로 UpRange만큼 → 그 자리에 멈춤. 날아가는 동안 점점 느려짐 (MinSpeed까지)
        float step = CurrentSpeed * Runner.DeltaTime;
        if (Traveled < Range)
        {
            transform.position += (Vector3)(Direction * step);
            Traveled += step;
        }
        else if (UpTraveled < UpRange)
        {
            transform.position += Vector3.up * step;
            UpTraveled += step;
        }

        if (Deceleration > 0f)
            CurrentSpeed = Mathf.Max(SpeedFloor, CurrentSpeed - Deceleration * Runner.DeltaTime);
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        if (!Object.IsValid || !HasStateAuthority || IsDead) return;
        if (!InvincibilityTimer.Expired(Runner)) return;

        if (other.CompareTag("Block"))
        {
            if (!CanPierceWall)
                Die();
            return;
        }
        
        // 자신과 같은 팀은 피격 대상이 아님. 같은 팀 거품 밟기 점프는 클라이언트도 예측하도록 PlayerMovement가 처리 (CanBeSteppedBy/OnStepped)
        if (!other.TryGetComponent(out IDamageable target) || IsAlly(target))
            return;

        // 맞기 직전 알림 (공중의 적에게 데미지 증가 같은 증강이 여기서 이 총알의 데미지를 바꿈)
        if (Owner != null && target is Entity hitEntity)
            Owner.NotifyBulletHitting(this, hitEntity);

        int hitCountBefore = target is Entity hitTarget ? hitTarget.HitCount : 0;
        target.TakeDamage(this);
        if (target is Entity damaged && damaged.HitCount != hitCountBefore) // 무적·피격 무시 등으로 막히면 효과도 없음
            ApplyStatusEffects(damaged);
        Die();
    }

    // 쏜 뒤 wallPierceSeconds가 지나기 전이면 벽을 뚫고 날아감
    private bool CanPierceWall
        => wallPierceSeconds > 0f && (Runner.Tick - SpawnTick) * Runner.DeltaTime < wallPierceSeconds;

    // 서버 전용: 데미지를 받은 상대에게 감속·스턴을 걺 (그 데미지로 죽었으면 생략)
    private void ApplyStatusEffects(Entity entity)
    {
        if (entity.IsDead) return;
        if (!entity.TryGetComponent(out StatusEffects status)) return;

        if (slowAmount > 0f && slowSeconds > 0f)
            status.ApplySlow(slowAmount, slowSeconds);
        if (stunSeconds > 0f)
            status.ApplyStun(stunSeconds);
    }

    // 이 거품을 stepper가 밟고 점프할 수 있는지. 서버와 클라이언트가 같은 결과를 내도록 동기화된 값만 사용
    public bool CanBeSteppedBy(Entity stepper, Vector2 footPosition)
    {
        if (stepper == null || !Object || !Object.IsValid || IsDead) return false;
        if (!InvincibilityTimer.ExpiredOrNotRunning(Runner)) return false;
        return OwnerTeam == stepper.Team && transform.position.y < footPosition.y;
    }

    // 서버 전용: 거품을 밟힌 뒤 처리 (증강 트리거 알림 + 터짐). 점프는 PlayerMovement가 함
    public void OnStepped(Entity stepper)
    {
        if (!HasStateAuthority || IsDead) return;
        if (stepper != null)
            stepper.NotifyBubbleStepped(this);
        WasStepped = true;
        Die();
    }

    private bool IsAlly(IDamageable target)
    {
        if (ReferenceEquals(target, Owner)) return true;
        return target is Entity entity && Owner != null && entity.Team == Owner.Team;
    }
}