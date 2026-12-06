using System;
using System.Collections.Generic;
using Fusion;
using Fusion.Addons.Physics;
using UnityEngine;

[RequireComponent(typeof(PlayerStats))]
public class Entity : NetworkBehaviour, IDamageable
{
    public PlayerStats Stats { get; private set; }
    // 매번 현재 스탯으로 계산하므로 라운드 중에 공격력/총 배율이 바뀌어도 바로 반영 (총알은 발사 순간 값 사용)
    public float Damage => Stats.Damage * (EquippedGun != null ? EquippedGun.Stats.DamageMultiplier : 1f);
    [Networked] private Gun EquippedGun { get; set; }
    [Networked] public int Team { get; set; }
    [Networked] public int HitCount { get; private set; } // 피격 연출 동기화용 (실제로 데미지를 받을 때마다 증가)
    // 마지막 피격 정보 (HitCount가 바뀔 때 함께 읽음). 쏜 사람 화면과 맞은 사람 화면만 흔들기 위해 기록
    [Networked] private PlayerRef LastAttacker { get; set; }
    [Networked] private float LastHitShake { get; set; } // 쏜 사람 총의 명중 흔들림 (쏜 사람이 나가도 값은 남음)
    [Networked] public NetworkString<_16> PlayerName { get; set; } // 서버가 연결 토큰에서 읽어 설정
    [Networked] public NetworkBool IsDead { get; private set; }
    [Networked] private int LastAttackTick { get; set; } // 마지막으로 사격하거나 상대를 맞춘 틱 (0이면 없음)
    [Networked] private int LastHitTick { get; set; }    // 마지막으로 맞은 틱 (0이면 없음)
    [Networked] public int IgnoreHitCharges { get; private set; }      // 피격 무시 횟수 (게임이 끝날 때까지 유지)
    [Networked] public int RoundIgnoreHitCharges { get; private set; } // 이번 라운드만 유지되는 피격 무시 횟수 (먼저 소모)
    public int TotalIgnoreHitCharges => IgnoreHitCharges + RoundIgnoreHitCharges;
    [Networked] public int BlockCount { get; private set; }  // 피격 무시로 막은 횟수 (막을 때마다 증가, 방어막 깨짐 연출 동기화용)
    [Networked] public int ReviveCount { get; private set; } // 부활(체력 가득·위치 이동)할 때마다 증가. 이때 체력이 차는 건 회복 연출을 하지 않음
    [Networked] public int Kills { get; private set; }       // 이번 게임 처치 수 (결과 화면용, 대기실로 돌아가면 초기화)
    [Networked] public float DamageDealt { get; private set; } // 이번 게임 상대에게 준 피해 (실제로 깎인 체력만)
    [Networked] private NetworkBool PermanentInvincible { get; set; } // 게임이 끝날 때까지 무적
    [Networked] private NetworkBool RoundInvincible { get; set; }     // 이번 라운드 동안 무적
    [Networked] private TickTimer InvincibleTimer { get; set; }       // N초 무적
    public bool IsInvincible => PermanentInvincible || RoundInvincible || (InvincibleTimer.IsRunning && !InvincibleTimer.Expired(Runner));

    [SerializeField] private EffectData hitEffect; // 플레이어 피격
    [SerializeField] private HitFlash hitFlash;    // 피격 시 하얗게 번쩍임
    [SerializeField] private EffectData deathEffect; // 라운드 중 쓰러질 때 (모든 화면)
    [SerializeField] private EffectData healEffect;  // 라운드 중 체력이 회복될 때 (모든 화면)
    [SerializeField] private float killShake = 0.6f; // 내가 처치했거나 쓰러졌을 때 화면 흔들림 세기
    [SerializeField] private BubbleBurst deathBurst;      // 쓰러질 때 팀 색 거품으로 터지며 사라짐 (모든 화면)
    [SerializeField] private EffectData appearEffect;    // 라운드 시작 때 캐릭터가 나타나는 순간 (모든 화면)
    [SerializeField] private float appearDuration = 0.45f; // 라운드 시작 때 0에서 튀어나오며 커지는 시간

    // 모든 클라이언트: 연출용 알림 (UI가 구독). 로컬에서 Render 중에 불림
    public static event Action<Entity, PlayerRef> DiedVisual;  // 라운드 중 쓰러짐 (처치한 플레이어, 모르면 None)
    public static event Action<Entity, float> HealedVisual;    // 라운드 중 체력 회복 (회복량)
    public static event Action<Entity, PlayerRef> HitVisual;   // 피격 (공격한 플레이어, 모르면 None)
    public event Action<Entity> BlockedVisual;                 // 피격 무시(방어막)로 공격을 막음

    private float lastRenderHealth;    // 회복 감지용: 지난 Render의 체력
    private bool lastRenderDead = true; // 지난 Render에 죽어 있었는지 (처음엔 비교하지 않음)
    private int lastRenderRound = -1;   // 등장 연출용: 지난 Render의 라운드 번호
    private float appearElapsed = float.MaxValue; // 등장 연출이 시작된 뒤 지난 시간 (연출 중이 아니면 큰 값)

    private Rigidbody2D rb;
    private Vector3 baseScale; // 크기 배율 1일 때의 크기
    private NetworkRigidbody2D networkRb;
    private Player.PlayerMovement movement;
    private Renderer[] renderers;
    private Canvas[] canvases;
    private ChangeDetector changes;
    private GameManager game;
    private readonly List<(TickTimer timer, Action revert)> timedReverts = new(); // 서버 전용: 시간제 스탯 효과 되돌리기

    
    private GameManager Game => game != null ? game : game = GameManager.Get(Runner);
    public bool CanAct => !IsDead && (Game == null || Game.CanAct);
    public bool InRound => !IsDead && (Game == null || Game.Phase == GamePhase.Playing); // 살아서 전투 중인 라운드
    public int Round => Game != null ? Game.Round : 0;
    public bool IsAirborne => movement != null && !movement.IsOnGround; // 서버 판정 기준 공중에 있는지

    public event Action Ticked; // 서버 전용: 매 시뮬레이션 틱마다 호출 (시간 트리거용)
    public event Action<Entity, float> HitEnemy; // 서버 전용: 내 공격이 상대에게 맞았을 때 (맞은 상대, 들어간 데미지)
    public event Action<Bullet, Entity> BulletHitting; // 서버 전용: 내 총알이 상대에게 맞기 직전 (총알, 맞을 상대). 여기서 총알 데미지를 바꾸면 그대로 들어감
    public event Action ReloadStarted;   // 서버 전용: 장전을 시작했을 때
    public event Action ReloadCompleted; // 서버 전용: 장전이 끝나 탄약이 찼을 때
    public event Action<Bullet> BulletFired;   // 서버 전용: 총알을 쏠 때 (총알마다, 스폰 직전)
    public event Action<Bullet> BubbleStepped; // 서버 전용: 자신이나 같은 팀의 거품(총알)을 밟았을 때
    public event Action<Entity> HitIgnored;    // 서버 전용: 피격 무시로 공격을 막았을 때 (공격한 플레이어, 없으면 null)
    public event Action RoundStarted;          // 서버 전용: 라운드 시작 카운트다운이 끝나 싸울 수 있게 됐을 때

    // Gun이 장전 상태가 바뀔 때 호출 (증강 트리거가 총 교체와 상관없이 플레이어에 구독할 수 있도록 중계)
    public void NotifyReloadStarted() => ReloadStarted?.Invoke();
    public void NotifyRoundStarted() => RoundStarted?.Invoke();
    public void NotifyReloadCompleted() => ReloadCompleted?.Invoke();
    public void NotifyBulletFired(Bullet bullet) => BulletFired?.Invoke(bullet);
    public void NotifyBubbleStepped(Bullet bullet) => BubbleStepped?.Invoke(bullet);
    public void NotifyBulletHitting(Bullet bullet, Entity target) => BulletHitting?.Invoke(bullet, target);
    public Gun Gun => EquippedGun;
    public GunStats GunStats => EquippedGun.Stats;
    public BulletStats BulletStats => EquippedGun.BulletStats; 

    public void Awake()
    {
        Stats = GetComponent<PlayerStats>();
        baseScale = transform.localScale;
        rb = GetComponent<Rigidbody2D>();
        networkRb = GetComponent<NetworkRigidbody2D>();
        movement = GetComponent<Player.PlayerMovement>();
        renderers = GetComponentsInChildren<Renderer>(true);
        canvases = GetComponentsInChildren<Canvas>(true);
    }

    public override void Spawned()
    {
        changes = GetChangeDetector(ChangeDetector.Source.SimulationState);

        if (HasStateAuthority)
        {
            ChangeGun(GetComponentInChildren<Gun>());
            if (Game != null)
                Game.OnPlayerSpawned(this);
        }

        ApplyDeadState();
    }

    public override void FixedUpdateNetwork()
    {
        ApplySize(); // 충돌 판정이 바뀐 크기를 바로 따르도록 시뮬레이션에서도 적용
        if (!HasStateAuthority) return;

        Ticked?.Invoke();
        UpdateTimedReverts();
    }

    // 서버 전용: seconds초 뒤에 revert 실행 (시간제 스탯 효과용). 라운드가 바뀌면 실행하지 않고 버림
    public void AddTimedRevert(float seconds, Action revert)
    {
        if (!HasStateAuthority || revert == null) return;
        timedReverts.Add((TickTimer.CreateFromSeconds(Runner, seconds), revert));
    }

    private void UpdateTimedReverts()
    {
        for (int i = timedReverts.Count - 1; i >= 0; i--)
        {
            if (!timedReverts[i].timer.Expired(Runner)) continue;

            Action revert = timedReverts[i].revert;
            timedReverts.RemoveAt(i);
            revert();
        }
    }

    public override void Render()
    {
        UpdateAppear();
        ApplySize(AppearScale()); // 크기 스탯은 동기화되므로 모든 클라이언트에서 같은 크기로 보임
        bool deadChanged = false, hit = false, revived = false;
        foreach (var change in changes.DetectChanges(this))
        {
            if (change == nameof(ReviveCount))
                revived = true;
            if (change == nameof(IsDead))
            {
                deadChanged = true;
                ApplyDeadState();
            }
            else if (change == nameof(HitCount))
            {
                hit = true;
                OnHitVisual();
            }
            else if (change == nameof(BlockCount))
            {
                BlockedVisual?.Invoke(this);
            }
        }

        bool inMatchPlay = Game != null && Game.Phase is GamePhase.Playing or GamePhase.AugmentSelect;
        if (deadChanged && IsDead && inMatchPlay)
            OnDeathVisual(hit ? LastAttacker : PlayerRef.None); // 같은 틱에 맞았으면 그 공격자가 처치

        // 회복: 살아 있는 채로 체력이 늘었을 때만 (부활/라운드 리셋은 제외)
        float health = Stats.Health;
        if (!IsDead && !lastRenderDead && !revived && inMatchPlay && health > lastRenderHealth + 0.01f)
            OnHealVisual(health - lastRenderHealth);
        lastRenderHealth = health;
        lastRenderDead = IsDead;
    }

    // 팀 색 (PlayerColorTag 설정). 없으면 흰색
    public Color TeamColor
    {
        get
        {
            var colorTag = GetComponentInChildren<Player.PlayerColorTag>();
            return colorTag != null ? colorTag.GetTeamColor(Team) : Color.white;
        }
    }

    private void OnDeathVisual(PlayerRef killer)
    {
        deathEffect.Play(transform.position);
        deathBurst?.Play(transform.position, TeamColor, Mathf.Max(0.5f, Stats.Size));

        PlayerRef local = Runner.LocalPlayer;
        if (local != PlayerRef.None && (local == Object.InputAuthority || local == killer))
            CameraShake.Shake(killShake);

        DiedVisual?.Invoke(this, killer);
    }

    private void OnHealVisual(float amount)
    {
        healEffect.Play(transform.position);
        HealedVisual?.Invoke(this, amount);
    }

    // 방어력을 비율로 적용: 받는 데미지 = 데미지 × 100 / (100 + 방어력)
    // 방어력 20 → 약 17% 감소, 100 → 50% 감소. 아무리 높아도 0이 되지 않아 여러 발로 나눠 쏘는 총도 공평하게 줄어듦
    // 방어력이 음수면 반대로 더 받음 (2 - 100 / (100 - 방어력)): -20 → 약 17% 증가, 최대 2배
    public static float DefenseMultiplier(float defense)
        => defense >= 0f ? 100f / (100f + defense) : 2f - 100f / (100f - defense);

    // 피격 연출 (모든 클라이언트). 화면 흔들림은 내가 맞았거나 내가 맞혔을 때만
    private void OnHitVisual()
    {
        hitEffect.Play(transform.position);
        if (hitFlash != null)
            hitFlash.Play(); // 맞은 캐릭터 번쩍임은 모든 화면에

        PlayerRef local = Runner.LocalPlayer;
        bool involved = local != PlayerRef.None && (local == Object.InputAuthority || local == LastAttacker);
        if (involved)
            CameraShake.Shake(LastHitShake);

        HitVisual?.Invoke(this, LastAttacker);
    }

    public void ChangeGun(Gun newGun)
    {
        EquippedGun = newGun;
    }

    public void TakeDamage(IAttacker attacker)
    {
        if (IsDead) return;
        if (Game != null && (Game.Phase != GamePhase.Playing || Game.WaitingReconnect)) return; // 로비 등 라운드 밖이나 나간 플레이어를 기다리는 동안은 무적
        if (IsInvincible) return; // 무적 효과 중에는 피격 무시 횟수도 쓰지 않음

        if (TryConsumeIgnoreHit())
        {
            BlockCount++;
            HitIgnored?.Invoke(attacker.Owner);
            return;
        }

        float damage = Mathf.Max(attacker.Damage * DefenseMultiplier(Stats.Defense), 0f);
        float healthBefore = Mathf.Max(Stats.Health, 0f);
        Stats.AddBonusStat(PlayerStatType.Health, -damage);
        Entity owner = attacker.Owner;
        if (owner != null && owner != this)
        {
            owner.DamageDealt += Mathf.Min(damage, healthBefore); // 남은 체력보다 많이 들어간 부분은 빼고 셈
            if (Stats.Health <= 0f) owner.Kills++;
        }
        LastAttacker = owner != null && owner.Object != null ? owner.Object.InputAuthority : PlayerRef.None;
        LastHitShake = owner != null && owner.Gun != null ? owner.Gun.Stats.GetStat(GunStatType.HitShake) : 0f;
        HitCount++;
        MarkCombat(CombatType.Hit);
        if (attacker.Owner != null)
        {
            attacker.Owner.MarkCombat(CombatType.Attack);
            attacker.Owner.HitEnemy?.Invoke(this, damage);
        }
        
        if (Stats.Health <= 0f)
            Die();
    }

    // 서버 전용: 피격 무시 횟수 추가. maxCharges > 0이면 전체 횟수가 그 이상 쌓이지 않음. 실제로 늘어난 횟수를 반환
    public int AddIgnoreHit(int count, bool roundOnly, int maxCharges = 0)
    {
        if (!HasStateAuthority || count <= 0) return 0;

        if (maxCharges > 0)
            count = Mathf.Min(count, maxCharges - TotalIgnoreHitCharges);
        if (count <= 0) return 0;

        if (roundOnly) RoundIgnoreHitCharges += count;
        else IgnoreHitCharges += count;
        return count;
    }

    // 서버 전용: 라운드 피격 무시 횟수를 최대 count만큼 제거 (시간제 효과 되돌리기용)
    public void RemoveRoundIgnoreHit(int count)
    {
        if (!HasStateAuthority || count <= 0) return;
        RoundIgnoreHitCharges = Mathf.Max(0, RoundIgnoreHitCharges - count);
    }

    // 서버 전용: 게임/라운드 동안 무적 추가
    public void AddInvincible(StatDuration duration)
    {
        if (!HasStateAuthority) return;

        if (duration == StatDuration.Permanent)
            PermanentInvincible = true;
        else
            RoundInvincible = true;
    }

    // 서버 전용: seconds초 동안 무적 추가. 이미 더 긴 무적이 남아 있으면 그대로 둠
    public void AddTimedInvincible(float seconds)
    {
        if (!HasStateAuthority) return;

        float remaining = InvincibleTimer.RemainingTime(Runner) ?? 0f;
        if (seconds > remaining)
            InvincibleTimer = TickTimer.CreateFromSeconds(Runner, seconds);
    }

    // 라운드 횟수를 먼저 쓰고, 없으면 영구 횟수를 씀
    private bool TryConsumeIgnoreHit()
    {
        if (RoundIgnoreHitCharges > 0)
        {
            RoundIgnoreHitCharges--;
            return true;
        }
        if (IgnoreHitCharges > 0)
        {
            IgnoreHitCharges--;
            return true;
        }
        return false;
    }

    // 서버 전용: 공격하거나 맞은 순간을 기록 (비전투 판정용). Both면 둘 다 기록
    public void MarkCombat(CombatType type)
    {
        if (!HasStateAuthority) return;

        if (type != CombatType.Hit) LastAttackTick = Runner.Tick;
        if (type != CombatType.Attack) LastHitTick = Runner.Tick;
    }

    // type에 해당하는 전투 이후 seconds초 이상 지났는지 (Both면 공격/피격 모두 그만큼 없어야 함)
    public bool IsOutOfCombat(float seconds, CombatType type = CombatType.Both)
    {
        bool attackOk = type == CombatType.Hit || Elapsed(LastAttackTick) >= seconds;
        bool hitOk = type == CombatType.Attack || Elapsed(LastHitTick) >= seconds;
        return attackOk && hitOk;
    }

    private float Elapsed(int tick)
        => tick == 0 ? float.MaxValue : (Runner.Tick - tick) * Runner.DeltaTime;

    // 라운드 사이에 증강(스탯 보너스)을 유지해야 하므로 Despawn하지 않고 사망 상태로만 전환
    public void Die()
    {
        if (!HasStateAuthority || IsDead) return;

        IsDead = true;
        ApplyDeadState();
    }

    // 서버 전용: 체력을 최대치로 채우고 지정 위치에서 부활
    public void Revive(Vector3 position)
    {
        if (!HasStateAuthority) return;

        Stats.SetBonusStat(PlayerStatType.Health, Stats.MaxHealth - Stats.GetDefaultStat(PlayerStatType.Health));
        EquippedGun!.RefillAmmo();
        
        rb.linearVelocity = Vector2.zero;
        if (networkRb != null)
            networkRb.Teleport(position);
        else
            transform.position = position;

        IsDead = false;
        ReviveCount++;
        LastAttackTick = 0; // 새 라운드는 비전투 상태로 시작
        LastHitTick = 0;
        if (TryGetComponent(out StatusEffects status))
            status.Clear(); // 이전 라운드의 감속·스턴 제거
        ApplyDeadState();
    }

    // 서버 전용: 최대 체력이 늘어난 만큼 현재 체력도 채움 (죽어 있으면 무시)
    public void HealByMaxHealthGain(float gain)
    {
        if (!HasStateAuthority || IsDead || gain <= 0f) return;
        Stats.AddBonusStat(PlayerStatType.Health, gain);
    }

    // 서버 전용: 최대 체력이 줄어 현재 체력이 더 많아졌으면 최대 체력에 맞춤
    public void ClampHealth()
    {
        if (!HasStateAuthority || IsDead) return;

        float over = Stats.Health - Stats.MaxHealth;
        if (over > 0f)
            Stats.AddBonusStat(PlayerStatType.Health, -over);

        if (Stats.Health <= 0f)
            Die();
    }

    // 서버 전용: 이번 라운드에만 적용된 보너스 스탯 초기화 (라운드 시작 시, 부활 전에 호출)
    public void ResetRoundStats()
    {
        if (!HasStateAuthority) return;

        timedReverts.Clear(); // 라운드 보너스를 통째로 지우므로 남은 되돌리기도 필요 없음
        RoundIgnoreHitCharges = 0;
        RoundInvincible = false;
        InvincibleTimer = TickTimer.None;
        Stats.ResetRoundBonuses();
        if (EquippedGun != null)
        {
            EquippedGun.Stats.ResetRoundBonuses();
            EquippedGun.ResetRoundEffects();
            if (EquippedGun.BulletStats != null) // 총알 스탯 컴포넌트가 없는 총도 있음
                EquippedGun.BulletStats.ResetRoundBonuses();
        }
    }

    // 서버 전용: 증강으로 얻은 보너스 스탯 초기화 (새 게임 시작 전)
    public void ResetStats()
    {
        if (!HasStateAuthority) return;

        timedReverts.Clear();
        Kills = 0;
        DamageDealt = 0f;
        IgnoreHitCharges = 0;
        RoundIgnoreHitCharges = 0;
        PermanentInvincible = false;
        RoundInvincible = false;
        InvincibleTimer = TickTimer.None;
        Stats.ResetBonuses();
        if (EquippedGun != null)
        {
            EquippedGun.Stats.ResetBonuses();
            EquippedGun.ResetBullet();
            if (EquippedGun.BulletStats != null)
                EquippedGun.BulletStats.ResetBonuses();
        }
    }

    // visualScale: 화면 연출용 추가 배율 (등장 연출). 시뮬레이션(충돌 판정)에서는 항상 1
    private void ApplySize(float visualScale = 1f)
    {
        transform.localScale = baseScale * (Mathf.Max(0.1f, Stats.Size) * visualScale);
    }

    // 새 라운드가 시작되면(부활해서 카운트다운 중) 0에서 튀어나오며 나타남
    private void UpdateAppear()
    {
        if (Game == null) return;

        int round = Game.Round;
        if (round != lastRenderRound)
        {
            bool first = lastRenderRound < 0;
            lastRenderRound = round;
            if (!first && Game.Phase == GamePhase.RoundStart && !IsDead)
            {
                appearElapsed = 0f;
                appearEffect.Play(transform.position);
            }
        }
        if (appearElapsed < appearDuration)
            appearElapsed += Time.deltaTime;
    }

    private float AppearScale()
    {
        if (appearElapsed >= appearDuration || appearDuration <= 0f) return 1f;

        // OutBack: 살짝 넘치게 커졌다가 제자리로
        float t = appearElapsed / appearDuration;
        const float c1 = 2.2f, c3 = c1 + 1f;
        float u = t - 1f;
        return Mathf.Max(0.01f, 1f + c3 * u * u * u + c1 * u * u); // 0 크기는 렌더러 경고가 날 수 있어 아주 작게
    }

    private void ApplyDeadState()
    {
        bool visible = !IsDead;
        rb.simulated = visible;

        foreach (Renderer r in renderers)
            r.enabled = visible;
        foreach (Canvas c in canvases)
            c.enabled = visible;
    }
}
