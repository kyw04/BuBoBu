using Fusion;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

public class Gun : NetworkBehaviour
{
    public GunStats Stats { get; private set; }
    public BulletStats BulletStats { get; private set; }
    [SerializeField] private NetworkPrefabRef bulletPrefab;
    [SerializeField] private Transform firePoint;
    [SerializeField] private EffectData fireEffect; // 플레이어 공격
    [SerializeField] private GunDatabase database;  // 총 증강으로 바꿀 수 있는 총 목록
    [SerializeField] private Image ammoImage;

    [Header("장전 완료 연출")]
    [SerializeField] private float readyPopDuration = 0.25f; // 커졌다 작아지는 데 걸리는 시간
    [SerializeField] private float readyPopScale = 1.4f;     // 가장 커질 때 배율
    [SerializeField] private Color readyFlashColor = Color.white; // 반짝일 때 색

    [Networked] private int Ammo { get; set; }
    [Networked] private TickTimer CooldownTimer { get; set; }
    [Networked] private TickTimer ReloadTimer { get; set; }
    [Networked] private Vector2 AimDirection { get; set; }
    [Networked] private int FireCount { get; set; } // 발사는 서버에서만 일어나므로 클라이언트 연출용으로 동기화
    [Networked] private int GunId { get; set; }     // 0 = 기본 총, n = database의 n-1번 총
    [Networked] public BulletAura CurrentAura { get; private set; } // 지금 쏘는 총알의 속성 (발밑 이펙트 표시용)

    private ChangeDetector changes;
    private SpriteRenderer spriteRenderer;
    private Sprite defaultSprite;
    [SerializeField] private SpriteRenderer tintRenderer; // 팀 색이 입혀지는 총 부분 (Gun Tint)
    private Sprite defaultTintSprite;

    // 장전 완료 연출 (클라이언트 화면용)
    private Vector3 ammoBaseScale;
    private Color ammoBaseColor;

    public GunDatabase Database => database;
    public GunData CurrentData => database != null ? database.Get(GunId - 1) : null;
    // 지금 총 모양 (베이스 + 팀 색 틴트). 총 데이터에 없으면 기본 총 모양
    public Sprite BaseSprite => GetBaseSprite(CurrentData);
    public Sprite TintSprite => GetTintSprite(CurrentData);

    // 아무 총 데이터의 모양 (총 선택 카드용). 비어 있는 쪽은 기본 총 모양으로
    public Sprite GetBaseSprite(GunData data) => data != null && data.BaseSprite != null ? data.BaseSprite : defaultSprite;
    public Sprite GetTintSprite(GunData data) => data != null && data.TintSprite != null ? data.TintSprite : defaultTintSprite;

    public int MaxAmmo => (int)Stats.GetStat(GunStatType.Ammo);
    public int CurrentAmmo => Ammo;
    public bool IsReloading => ReloadTimer.IsRunning;
    // 지금 바로 쏠 수 있는지 (Fire의 조건과 같음)
    public bool CanFire => !IsReloading && Ammo > 0 && CooldownTimer.ExpiredOrNotRunning(Runner);

    public float AmmoFill
    {
        get
        {
            if (IsReloading)
            {
                // 마지막 반짝임 시간 전에 다 차도록, 장전 시간에서 반짝임 시간을 뺀 동안 채움
                float total = Stats.GetStat(GunStatType.ReloadTime);
                float fillTime = total - Mathf.Min(readyPopDuration, total);
                float remaining = (ReloadTimer.RemainingTime(Runner) ?? 0f) - (total - fillTime);
                return fillTime > 0f ? Mathf.Clamp01(1f - remaining / fillTime) : 1f;
            }
            return MaxAmmo > 0 ? (float)Ammo / MaxAmmo : 0f;
        }
    }

    private Entity owner;
    private float orbitRadius;

    // 서버 전용: 증강으로 바꾼 총알. 발사는 서버에서만 하므로 동기화하지 않음
    private NetworkPrefabRef permanentBullet; // 게임이 끝날 때까지
    private NetworkPrefabRef roundBullet;     // 이번 라운드/시간 한정 (permanentBullet보다 우선)
    private NetworkPrefabRef defaultsPrefab;  // BulletStats 기본값을 맞춰 둔 총알 프리팹

    // 서버 전용: 탄약 소모 없음 (InfiniteAmmoEffect)
    private bool permanentInfiniteAmmo; // 게임이 끝날 때까지
    private int roundInfiniteAmmo;      // 이번 라운드/시간 한정. 겹쳐 걸린 수만큼 쌓임
    public bool HasInfiniteAmmo => permanentInfiniteAmmo || roundInfiniteAmmo > 0;

    // 서버 전용: 탄약 소모 없음 효과 추가. roundOnly면 라운드가 바뀔 때 풀림
    public void AddInfiniteAmmo(bool roundOnly)
    {
        if (roundOnly) roundInfiniteAmmo++;
        else permanentInfiniteAmmo = true;
    }

    // 서버 전용: 시간 한정 탄약 소모 없음 하나를 풀음
    public void RemoveRoundInfiniteAmmo() => roundInfiniteAmmo = Mathf.Max(0, roundInfiniteAmmo - 1);

    public NetworkPrefabRef CurrentBulletPrefab
        => roundBullet.IsValid ? roundBullet : permanentBullet.IsValid ? permanentBullet : bulletPrefab;

    // 서버 전용: 쏘는 총알을 prefab으로 교체. roundOnly면 라운드가 바뀔 때 원래 총알로 돌아감
    public void SetBullet(NetworkPrefabRef prefab, bool roundOnly)
    {
        if (!prefab.IsValid) return;
        if (roundOnly) roundBullet = prefab;
        else permanentBullet = prefab;
        RefreshBulletDefaults();
    }

    // 서버 전용: 라운드/시간 한정 총알을 되돌림. prefab을 주면 그 총알일 때만 되돌림 (다른 증강이 덮어쓴 경우 유지)
    public void ClearRoundBullet(NetworkPrefabRef prefab = default)
    {
        if (!prefab.IsValid || roundBullet == prefab)
            roundBullet = default;
        RefreshBulletDefaults();
    }

    // 서버 전용: 라운드/시간 한정 효과를 모두 되돌림 (라운드 시작 시)
    public void ResetRoundEffects()
    {
        ClearRoundBullet();
        roundInfiniteAmmo = 0;
    }

    // 서버 전용: 증강으로 바꾼 총알과 탄약 소모 없음 효과를 모두 되돌림 (새 게임 시작 전)
    public void ResetBullet()
    {
        permanentBullet = default;
        roundBullet = default;
        permanentInfiniteAmmo = false;
        roundInfiniteAmmo = 0;
        RefreshBulletDefaults();
    }

    // 총의 총알 스탯(BulletStats)이 지금 쏘는 총알 프리팹의 기본값을 따르게 함
    // 증강 조건/고정 효과가 총의 총알 스탯을 읽을 때 바뀐 총알 기준 값이 나오도록
    private void RefreshBulletDefaults()
    {
        if (BulletStats == null || Runner == null) return;

        NetworkPrefabRef prefab = CurrentBulletPrefab;
        if (prefab == defaultsPrefab) return;
        defaultsPrefab = prefab;

        BulletStats source = null;
        BulletAura aura = BulletAura.None;
        if (prefab.IsValid)
        {
            NetworkObjectGuid guid = (System.Guid)prefab;
            NetworkObject prefabObject = Runner.Prefabs.Load(Runner.Prefabs.GetId(guid), isSynchronous: true);
            if (prefabObject != null)
            {
                source = prefabObject.GetComponent<BulletStats>();
                if (prefabObject.TryGetComponent(out Bullet bullet))
                    aura = bullet.Aura;
            }
        }
        if (HasStateAuthority)
            CurrentAura = aura;

        if (source == null)
            Debug.LogWarning($"[Gun] Bullet prefab ({prefab}) has no BulletStats, so its default bullet stats could not be changed.");
        BulletStats.UseDefaultsOf(source);
    }
    
    private void Awake()
    {
        Stats = GetComponent<GunStats>();
        BulletStats = GetComponent<BulletStats>(); // 증강으로 얻은 총알 스탯 보너스를 모아 두는 곳. 쏠 때 총알에 복사됨
        spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer != null)
            defaultSprite = spriteRenderer.sprite;
        if (tintRenderer != null)
            defaultTintSprite = tintRenderer.sprite;
        if (ammoImage != null)
        {
            ammoBaseScale = ammoImage.rectTransform.localScale;
            ammoBaseColor = ammoImage.color;
        }
    }

    public override void Spawned()
    {
        owner = GetComponentInParent<Entity>();
        orbitRadius = transform.localPosition.magnitude;
        changes = GetChangeDetector(ChangeDetector.Source.SimulationState);
        ApplyAim();
        ApplyGunData();

        if (HasStateAuthority)
        {
            RefreshBulletDefaults();
            RefillAmmo();
        }
    }

    public override void FixedUpdateNetwork()
    {
        if (!HasStateAuthority) return;

        if (ReloadTimer.Expired(Runner))
        {
            ReloadTimer = TickTimer.None;
            RefillAmmo();
            if (owner != null) owner.NotifyReloadCompleted();
        }
    }

    public override void Render()
    {
        ApplyAim();
        ammoImage.fillAmount = AmmoFill;
        UpdateReadyPop();

        foreach (var change in changes.DetectChanges(this))
        {
            if (change == nameof(FireCount))
            {
                fireEffect.Play(firePoint.position, firePoint.rotation);
                if (HasInputAuthority) // 내가 쏠 때만 내 화면 흔들림
                    CameraShake.Shake(Stats.GetStat(GunStatType.FireShake));
            }
            else if (change == nameof(GunId))
                ApplyGunData();
        }
    }

    // 다음 공격까지 기다리는 시간(연사 쿨타임/장전)의 마지막 부분에 총알 표시가 반짝이며 커졌다 작아짐
    // 반짝임이 끝나는 순간이 곧 다시 쏠 수 있게 되는 순간
    private void UpdateReadyPop()
    {
        float wave = 0f;
        if (TryGetFireWait(out float remaining, out float total) && remaining > 0f)
        {
            // 기다리는 시간이 연출 시간보다 짧으면 기다리는 시간 전체를 연출로 씀
            float duration = Mathf.Min(readyPopDuration, total);
            if (duration > 0f && remaining <= duration)
            {
                float t = 1f - remaining / duration;
                wave = Mathf.Sin(t * Mathf.PI); // 0 → 1 → 0
            }
        }

        ammoImage.rectTransform.localScale = ammoBaseScale * Mathf.Lerp(1f, readyPopScale, wave);
        ammoImage.color = Color.Lerp(ammoBaseColor, readyFlashColor, wave);
    }

    // 다시 쏠 수 있을 때까지 남은 시간과 전체 대기 시간. 장전 중이면 장전, 아니면 연사 쿨타임 기준
    // 탄약이 없는데 장전 중도 아니면 언제 쏠 수 있을지 모르므로 false
    private bool TryGetFireWait(out float remaining, out float total)
    {
        remaining = 0f;
        total = 0f;
        if (IsReloading)
        {
            remaining = ReloadTimer.RemainingTime(Runner) ?? 0f;
            total = Stats.GetStat(GunStatType.ReloadTime);
        }
        else if (Ammo > 0 && CooldownTimer.IsRunning)
        {
            remaining = CooldownTimer.RemainingTime(Runner) ?? 0f;
            total = Stats.GetStat(GunStatType.FireSpeed);
        }
        else
            return false;

        // 장전과 쿨타임이 겹치면 더 늦게 끝나는 쪽까지 기다려야 쏠 수 있음
        float cooldown = CooldownTimer.RemainingTime(Runner) ?? 0f;
        if (IsReloading && cooldown > remaining)
        {
            remaining = cooldown;
            total = Stats.GetStat(GunStatType.FireSpeed);
        }
        return true;
    }

    // 서버 전용: database의 index번 총으로 교체. -1이면 기본 총
    public void SetGun(int index)
    {
        if (!HasStateAuthority) return;

        GunId = index + 1;
        ApplyGunData(); // 데디케이티드 서버는 Render가 안 돌 수 있으므로 바로 적용

        ReloadTimer = TickTimer.None;
        RefillAmmo();
    }

    public void ResetGun() => SetGun(-1);

    public void Aim(Vector2 aimPoint)
    {
        Vector2 direction = aimPoint - (Vector2)transform.parent.position;
        if (direction.sqrMagnitude < 0.0001f) return;

        AimDirection = direction.normalized;
        ApplyAim();
    }

    public void Fire()
    {
        if (!CanFire)
            return;

        CooldownTimer = TickTimer.CreateFromSeconds(Runner, Stats.GetStat(GunStatType.FireSpeed));

        float halfAngle = Stats.GetStat(GunStatType.Angle) / 2f;
        int count = (int)Stats.GetStat(GunStatType.BulletCount);
        Vector2 forward = (firePoint.position - transform.position).normalized;

        // 한 번 쏠 때 나가는 총알(산탄)은 모두 같은 발사 번호를 가짐
        int shotNumber = FireCount + 1;
        int magazineIndex = Mathf.Max(1, MaxAmmo - Ammo + 1);
        bool isLastInMagazine = Ammo == 1;
        for (int i = 0; i < count; i++)
        {
            Vector2 direction = Quaternion.Euler(0, 0, Random.Range(-halfAngle, halfAngle)) * forward;
            Runner.Spawn(CurrentBulletPrefab, firePoint.position, onBeforeSpawned: (runner, obj) =>
            {
                Bullet bullet = obj.GetComponent<Bullet>();
                bullet.Initialize(owner, runner, direction, shotNumber, magazineIndex, isLastInMagazine);
                if (owner != null) owner.NotifyBulletFired(bullet); // 스폰 전에 알려서 증강이 바꾼 스탯이 처음부터 적용되게 함
            });
        }

        FireCount++;
        if (owner != null) owner.MarkCombat(CombatType.Attack); // 맞추지 않아도 사격하면 전투 중으로 봄
        if (!HasInfiniteAmmo && --Ammo <= 0)
            Reload();
    }

    public void Reload()
    {
        if (IsReloading || Ammo >= MaxAmmo) return;

        ReloadTimer = TickTimer.CreateFromSeconds(Runner, Stats.GetStat(GunStatType.ReloadTime));
        if (HasStateAuthority && owner != null) owner.NotifyReloadStarted();
    }

    public void RefillAmmo() => Ammo = MaxAmmo;

    // 서버 전용: 현재 탄약에 amount발 추가. allowOverMax가 아니면 최대 탄약까지만 채움. 실제로 늘어난 양을 반환
    // cancelReload면 장전 중일 때 장전을 멈춰서 채운 탄약을 바로 쏠 수 있게 함
    public int AddAmmo(int amount, bool allowOverMax, bool cancelReload)
    {
        if (!HasStateAuthority || amount <= 0) return 0;

        int target = Ammo + amount;
        if (!allowOverMax)
            target = Mathf.Min(target, MaxAmmo);

        int added = Mathf.Max(0, target - Ammo);
        if (added == 0) return 0;

        Ammo = target;
        if (cancelReload && IsReloading)
            ReloadTimer = TickTimer.None;
        return added;
    }
    
    private void ApplyGunData()
    {
        GunData data = CurrentData;
        Stats.SetData(data);

        if (spriteRenderer != null)
            spriteRenderer.sprite = BaseSprite;
        if (tintRenderer != null)
            tintRenderer.sprite = TintSprite;
    }

    private void ApplyAim()
    {
        Vector2 direction = AimDirection == Vector2.zero ? Vector2.right : AimDirection;
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

        transform.localPosition = direction * orbitRadius;
        transform.localRotation = Quaternion.Euler(0f, 0f, angle);

        Vector3 scale = transform.localScale;
        scale.y = Mathf.Abs(scale.y) * (direction.x < 0f ? -1f : 1f);
        transform.localScale = scale;
    }

    private void OnDrawGizmosSelected()
    {
        if (firePoint == null) return;

        Gizmos.color = Color.red;
        float range = Stats != null ? Stats.GetStat(GunStatType.Angle) : 30f;
        Vector2 direction = firePoint.position - transform.position;
        Vector2 dir2 = Quaternion.Euler(0, 0, range / 2) * direction;
        Vector2 dir3 = Quaternion.Euler(0, 0, -range / 2) * direction;
        Gizmos.DrawRay(firePoint.position, dir2.normalized * 5);
        Gizmos.DrawRay(firePoint.position, dir3.normalized * 5);
    }
}
