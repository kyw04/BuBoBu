using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 화면 위쪽 팀별 플레이어 슬롯에 체력을 표시. 점수판 Canvas에 붙음
// 내 팀은 나를 첫 슬롯에, 나머지는 입장 순서(PlayerId)대로 슬롯을 채우고, 비어 있는 슬롯은 숨김
public class TeamHealthUI : MonoBehaviour
{
    [System.Serializable]
    public struct Slot
    {
        public CanvasGroup group; // 슬롯 전체 (빈 슬롯이면 숨김)
        public Image healthBar;   // Filled 이미지
        public Image delayHealthBar; // 체력바 뒤의 흰 잔상 바. 맞으면 잠깐 머물렀다가 천천히 줄어듦 (없어도 됨)
        public Image healHealthBar;  // 체력바 뒤의 초록 바. 회복하면 먼저 차오르고 체력바가 따라옴 (없어도 됨)
        public TextMeshProUGUI maxHealthBarText;
        public TextMeshProUGUI healthBarText;
        public Image gunImage;         // 지금 들고 있는 총 (베이스)
        public Image gunTintImage;     // 총의 팀 색 부분 (틴트)
        public Image[] augmentImages;  // 얻은 증강 아이콘 (얻은 순서, 칸보다 많으면 앞에서부터만 표시)
    }

    [SerializeField] private GameManager game; // 같은 씬의 GameManager
    [SerializeField] private Slot[] team1Slots;
    [SerializeField] private Slot[] team2Slots;
    [SerializeField] private AugmentTooltip augmentTooltip; // 증강/총에 마우스를 올리면 뜨는 설명창 (앞쪽 칸만)
    // 색(체력바, 총 틴트 등)은 프리팹에 정해 둔 색을 그대로 씀
    // 체력바 색만 피격/회복 번쩍임 동안 잠깐 바뀌고, 끝나면 프리팹 색으로 돌아옴

    [Header("딜레이 체력바 (흰 잔상)")]
    [SerializeField] private float delayHoldTime = 0.4f;   // 맞은 뒤 잔상이 그대로 머무는 시간 (연속으로 맞으면 다시 셈)
    [SerializeField] private float delayDrainSpeed = 0.8f; // 잔상이 줄어드는 속도 (초당 체력 비율)

    [Header("회복 잔상")]
    [SerializeField] private float healFillSpeed = 0.6f;   // 회복 시 체력바가 초록 바를 따라 차오르는 속도 (초당 체력 비율)
    [SerializeField] private float healFlashDuration = 0.35f; // 회복 순간 체력바가 초록으로 빛나는 시간
    [SerializeField] private Color healFlashColor = new(0.55f, 1f, 0.55f, 1f);

    [Header("슬롯 순서 바뀜")]
    [SerializeField] private float slotMoveDuration = 0.4f;  // 뒤 칸 ↔ 앞 칸으로 돌며 바뀌는 시간
    [SerializeField] private float slotOrbitRadius = 60f;    // 돌 때 옆으로 벌어지는 거리 (UI 픽셀)
    [SerializeField] private float slotOrbitScale = 0.12f;   // 돌 때 앞으로 오는 칸은 이만큼 커지고, 뒤로 가는 칸은 작아짐
    [SerializeField] private float slotPromoteScale = 0.9f;  // 앞 칸으로 올라올 때 이 크기에서 시작

    [Header("증강/총 획득 연출")]
    [SerializeField] private float acquirePopDuration = 0.45f; // 새 칸이 튀어나오는 시간
    [SerializeField] private float acquireStagger = 0.12f;     // 여러 개를 한꺼번에 얻었을 때 칸 사이 간격
    [SerializeField] private float acquireGlowDuration = 0.6f; // 아이콘이 랭크 색으로 빛났다가 원래 색으로 돌아오는 시간

    [Header("피격 번쩍임")]
    [SerializeField] private float flashDuration = 0.12f;  // 맞는 순간 체력바가 하얗게 번쩍이는 시간
    [SerializeField] private Color flashColor = Color.white;

    [Header("체력바 흔들림")]
    [SerializeField] private float shakeDamageRatio = 0.15f; // 한 번에 최대 체력의 이 비율 이상 잃으면 흔들림
    [SerializeField] private float shakeDuration = 0.25f;
    [SerializeField] private float shakeStrength = 8f;       // 최대 흔들림 거리 (UI 픽셀). 피해가 클수록 세짐 (최대 2배)

    [Header("위험 상태 (체력이 낮을 때)")]
    [SerializeField, Range(0f, 1f)] private float lowHealthRatio = 0.3f; // 이 비율 이하이면 위험 연출
    [SerializeField] private float pulseScale = 0.08f;                    // 심장박동 때 체력바가 커지는 정도 (위험할수록 최대 이만큼)
    [SerializeField] private Color lowHealthTextColor = new(1f, 0.25f, 0.25f, 1f); // 위험할 때 체력 숫자 색
    [SerializeField] private float textJitter = 1.5f;                     // 체력 숫자 떨림 거리 (UI 픽셀, 위험할수록 최대 이만큼)

    [Header("체력 숫자 롤링")]
    [SerializeField] private float numberRollSharpness = 12f; // 클수록 숫자가 빨리 실제 값을 따라감

    // 플레이어별 체력 연출 값. 슬롯이 아니라 플레이어를 따라다니므로, 표시 순서가 바뀌어 다른 슬롯으로 옮겨가도 잔상 등이 이어짐
    // 슬롯에 안 보이는 플레이어도 매 프레임 갱신 (앞 슬롯으로 올라온 순간에도 방금 맞은 잔상이 보이도록)
    private class HealthAnim
    {
        public float ratio;       // 실제 체력 비율
        public float health;      // 실제 체력 (죽었으면 0)
        public float main;        // 체력바가 표시하는 비율 (회복 중엔 실제보다 낮음)
        public float delay;       // 흰 잔상 바가 표시하는 비율
        public float delayHold;   // 잔상이 머물 남은 시간
        public float flash;       // 번쩍임 남은 시간
        public float healFlash;   // 회복 번쩍임 남은 시간
        public float shake;       // 흔들림 남은 시간
        public float shakePower;  // 이번 흔들림 세기
        public float shownHealth; // 숫자로 표시 중인 체력
        public int reviveCount;   // 마지막으로 본 부활 횟수
    }

    // 슬롯(체력바)별 화면 상태 (원래 색/위치 등)
    private class BarState
    {
        public Entity entity;     // 지난 프레임에 이 슬롯에 보인 플레이어
        public bool shaking;      // 지난 프레임에 흔들고 있었는지 (끝날 때 한 번만 제자리로)
        public Color baseColor;   // 프리팹에 정해 둔 체력바 색
        public RectTransform shakeTarget; // 흔들 대상 (체력바의 부모 = 배경). 심장박동 펄스도 여기에
        public Vector2 shakeBasePos;
        public Vector3 baseScale;
        public float beatPhase;           // 심장박동 진행 (0~1)
        public bool lowHealthShown;       // 지난 프레임에 위험 연출 중이었는지 (끝날 때 한 번만 되돌리려고)
        public TextMeshProUGUI text;      // 체력 숫자
        public Color textBaseColor;
        public RectTransform jitterTarget; // 떨 대상 (숫자의 부모. 숫자 자체는 레이아웃이 위치를 정함)
        public Vector2 jitterBasePos;
    }

    // 슬롯별 증강/총 칸 상태. 새로 생긴 칸만 튀어나오게 하려고 이미 보여준 개수를 기억
    private class AcquireState
    {
        public Entity entity;
        public int shownCount;  // 튀어나오는 연출까지 끝낸(보이는) 증강 칸 수
        public Sprite gunSprite; // 지금 보이는 총
    }

    // 슬롯 칸 이동 연출 상태 (키: 슬롯 전체 CanvasGroup)
    private class SlotMotion
    {
        public Entity entity;      // 지난 프레임에 이 칸에 보인 플레이어
        public Vector2 basePos;    // 프리팹에 놓인 칸 위치
        public Vector3 baseScale;
        public Vector2 fromPos;    // 이동 시작 위치 (원래 있던 칸)
        public float fromAlpha;
        public bool promote;       // 뒤 칸에서 앞 칸으로 오는 중인지
        public float elapsed;      // 이동 시작 뒤 지난 시간
        public bool moving;        // 지난 프레임에 이동 중이었는지 (끝날 때 한 번만 제자리로)
    }

    private readonly Dictionary<CanvasGroup, SlotMotion> slotMotions = new();
    private Entity[] prevSlotEntities = new Entity[0];
    private readonly Dictionary<Image, BarState> barStates = new();
    private readonly Dictionary<Entity, HealthAnim> anims = new();
    private static readonly HealthAnim EmptyAnim = new() { ratio = 1f, main = 1f, delay = 1f }; // 빈 슬롯
    private readonly List<Entity> staleAnims = new();
    private Entity focusTarget; // 내가 마지막으로 때린 상대. 상대 팀 맨 앞 슬롯에 보임
    private readonly Dictionary<Image, AcquireState> acquireStates = new(); // 키: 첫 증강 아이콘 (칸을 늘려도 그대로)
    private AugmentUI augmentUI; // 내 증강 선택 창 (열려 있는 동안 획득 연출을 미룸)
    private bool augmentUISearched;
    private readonly List<Entity> team1 = new();
    private readonly List<Entity> team2 = new();
    private readonly Dictionary<Image, float> fullWidths = new(); // Sliced 체력바의 체력 100% 폭
    private static readonly List<AugmentData> visibleAugments = new(); // 표시할 증강 (매 프레임 재사용)

    private System.Comparison<Entity> bySlotOrder;

    // 슬롯 순서: 로컬 플레이어가 맨 앞 → 살아 있는 플레이어가 쓰러진 플레이어보다 앞
    // → 내가 마지막으로 때린 상대(살아 있을 때) → 그 외에는 입장 순서
    private int CompareSlotOrder(Entity a, Entity b)
    {
        bool aLocal = a.Object.HasInputAuthority;
        bool bLocal = b.Object.HasInputAuthority;
        if (aLocal != bLocal) return aLocal ? -1 : 1;

        if (a.IsDead != b.IsDead) return a.IsDead ? 1 : -1; // 쓰러지면 남은 플레이어가 앞으로

        bool aFocus = a == focusTarget && !a.IsDead;
        bool bFocus = b == focusTarget && !b.IsDead;
        if (aFocus != bFocus) return aFocus ? -1 : 1;

        return a.Object.InputAuthority.PlayerId.CompareTo(b.Object.InputAuthority.PlayerId);
    }

    private void OnEnable()
    {
        Entity.HealedVisual += OnHealed;
        Entity.HitVisual += OnHit;
    }

    private void OnDisable()
    {
        Entity.HealedVisual -= OnHealed;
        Entity.HitVisual -= OnHit;
    }

    // 회복한 플레이어의 체력바를 잠깐 초록으로 빛나게 함
    private void OnHealed(Entity entity, float amount)
    {
        if (anims.TryGetValue(entity, out HealthAnim anim))
            anim.healFlash = healFlashDuration;
    }

    // 내가 상대를 맞히면 그 상대를 상대 팀 맨 앞 슬롯에 보여줌
    private void OnHit(Entity victim, Fusion.PlayerRef attacker)
    {
        if (victim == null || game == null || !game.Object || !game.Object.IsValid || victim.Runner != game.Runner) return;
        if (attacker == Fusion.PlayerRef.None || attacker != game.Runner.LocalPlayer) return;
        if (victim.Object.InputAuthority == attacker) return;
        focusTarget = victim;
    }

    // 내 증강 선택 창이 떠 있으면 상단 칸 획득 연출을 미룸 (창이 닫힌 뒤 한꺼번에 튀어나옴)
    private bool IsAugmentPanelOpen()
    {
        if (!augmentUISearched)
        {
            augmentUISearched = true;
            augmentUI = FindAnyObjectByType<AugmentUI>(FindObjectsInactive.Include);
        }
        return augmentUI != null && augmentUI.IsOpen;
    }

    private void Update()
    {
        if (game == null || !game.Object || !game.Object.IsValid) return;

        team1.Clear();
        team2.Clear();
        bool roundReset = game.Phase == GamePhase.RoundStart;
        foreach (Entity entity in game.Players)
        {
            if (entity == null || !entity.Object || !entity.Object.IsValid) continue;
            (entity.Team == 0 ? team1 : team2).Add(entity);
            UpdateAnim(entity, roundReset);
        }
        RemoveStaleAnims();
        if (game.Phase == GamePhase.Lobby) focusTarget = null;

        bySlotOrder ??= CompareSlotOrder;
        team1.Sort(bySlotOrder);
        team2.Sort(bySlotOrder);

        Apply(team1Slots, team1);
        Apply(team2Slots, team2);
    }

    // 총 이미지(베이스 + 틴트)와 얻은 증강 아이콘. 아이콘이 없는 칸은 꺼서 빈 흰 사각형이 보이지 않게 함
    // showTooltip: 앞쪽(맨 앞) 칸만 true. 뒤에 겹쳐 있는 칸은 마우스를 올려도 설명이 뜨지 않음
    private void ApplyGunAndAugments(ref Slot slot, Entity entity, bool showTooltip)
    {
        Gun gun = entity != null ? entity.Gun : null;
        SetIcon(slot.gunImage, gun != null ? gun.BaseSprite : null);
        SetIcon(slot.gunTintImage, gun != null ? gun.TintSprite : null);

        // 총 칸(Gun Background: 틴트 이미지의 부모)도 마우스를 올리면 총 이름/효과 표시. 기본 총(총 데이터 없음)은 표시 안 함
        GunData gunData = showTooltip && gun != null ? gun.CurrentData : null;
        if (slot.gunTintImage != null)
            SetHover(slot.gunTintImage.transform.parent, gunData != null ? gunData.DisplayName : null,
                gunData != null ? gunData.Description : null, Color.white);

        if (slot.augmentImages == null || slot.augmentImages.Length == 0) return;

        // 무작위 증강을 주는 증강은 표시하지 않음 (그걸로 얻은 증강만 보임)
        visibleAugments.Clear();
        AugmentSelector selector = null;
        if (entity != null && entity.TryGetComponent(out selector))
        {
            for (int i = 0; i < selector.AcquiredCount; i++)
            {
                AugmentData augment = selector.GetAcquired(i);
                if (augment != null && !augment.HasEffect<RandomAugmentEffect>())
                    visibleAugments.Add(augment);
            }
        }

        // 칸이 모자라면 늘림 (줄이지는 않음, 남는 칸은 숨김)
        if (visibleAugments.Count > slot.augmentImages.Length)
            slot.augmentImages = AddAugmentSlots(slot.augmentImages, visibleAugments.Count);

        // 획득 연출 상태. 처음 보거나 슬롯의 플레이어가 바뀌면 지금 가진 것은 연출 없이 그대로 보여줌
        Sprite gunSprite = gun != null ? gun.BaseSprite : null;
        if (!acquireStates.TryGetValue(slot.augmentImages[0], out AcquireState acquire) || acquire.entity != entity)
        {
            acquire = new AcquireState { entity = entity, shownCount = visibleAugments.Count, gunSprite = gunSprite };
            acquireStates[slot.augmentImages[0]] = acquire;
        }
        bool inLobby = game.Phase == GamePhase.Lobby; // 대기실로 돌아가며 초기화될 때는 연출 없음
        if (inLobby || visibleAugments.Count < acquire.shownCount)
            acquire.shownCount = visibleAugments.Count;
        bool canPop = !IsAugmentPanelOpen(); // 내 선택 창이 떠 있는 동안 새 칸은 숨겨 두고 닫히면 튀어나옴

        // 앞 칸부터 채움
        for (int i = 0; i < slot.augmentImages.Length; i++)
        {
            AugmentData augment = i < visibleAugments.Count ? visibleAugments[i] : null;
            SetIcon(slot.augmentImages[i], augment != null ? augment.Icon : null);
            SetAugmentBackground(slot.augmentImages[i], augment != null && (canPop || i < acquire.shownCount));
            SetAugmentHover(slot.augmentImages[i], showTooltip ? augment : null, selector);
        }

        if (!canPop) return;

        // 새로 얻은 증강: 차례로 튀어나오며 랭크 색으로 빛남
        for (int i = acquire.shownCount; i < visibleAugments.Count; i++)
        {
            Image icon = slot.augmentImages[i];
            if (icon == null || icon.transform.parent == null) continue;

            Color glow = Color.white;
            if (selector != null && selector.Database != null
                && selector.Database.TryGetRankSetting(visibleAugments[i].Rank, out AugmentRankSetting rank))
                glow = Color.Lerp(rank.color, Color.white, 0.25f);
            PlayAcquirePop(icon.transform.parent, icon, glow, (i - acquire.shownCount) * acquireStagger);
        }
        acquire.shownCount = visibleAugments.Count;

        // 총이 바뀜 (총 선택 증강): 총 칸이 튀어나옴
        if (gunSprite != acquire.gunSprite)
        {
            if (!inLobby && gunSprite != null && slot.gunTintImage != null && slot.gunTintImage.transform.parent != null)
                PlayAcquirePop(slot.gunTintImage.transform.parent, null, Color.white, 0f);
            acquire.gunSprite = gunSprite;
        }
    }

    // 칸(배경)이 0에서 커지며 튀어나오고, 아이콘은 glow 색에서 원래 색으로 돌아옴
    private void PlayAcquirePop(Transform background, Image icon, Color glow, float delay)
    {
        background.DOKill(complete: true); // 이전 연출이 남아 있으면 끝 상태로 맞춘 뒤 다시
        Vector3 scale = background.localScale;
        background.localScale = Vector3.zero;
        background.DOScale(scale, acquirePopDuration)
            .SetDelay(delay)
            .SetEase(Ease.OutBack, 2.5f)
            .SetLink(background.gameObject);

        if (icon == null) return;
        icon.DOKill(complete: true);
        Color baseColor = icon.color;
        icon.color = glow;
        icon.DOColor(baseColor, acquireGlowDuration)
            .SetDelay(delay + acquirePopDuration * 0.5f)
            .SetLink(icon.gameObject);
    }

    // 증강 칸(아이콘의 부모)에 표시할 증강을 넘김. 이름은 랭크 색으로
    private void SetAugmentHover(Image icon, AugmentData augment, AugmentSelector selector)
    {
        if (icon == null) return;

        Color nameColor = Color.white;
        if (augment != null && selector != null && selector.Database != null
            && selector.Database.TryGetRankSetting(augment.Rank, out AugmentRankSetting rank))
            nameColor = rank.color;
        SetHover(icon.transform.parent, augment != null ? augment.DisplayName : null,
            augment != null ? augment.Description : null, nameColor);
    }

    // 칸(거품 배경)에 마우스 올림 처리를 붙이고 표시할 내용을 넘김. title이 비면 설명이 뜨지 않음
    private void SetHover(Transform target, string title, string description, Color titleColor)
    {
        if (target == null) return;
        if (!target.TryGetComponent(out AugmentSlotHover hover))
            hover = target.gameObject.AddComponent<AugmentSlotHover>();
        hover.Set(augmentTooltip, title, description, titleColor);
    }

    // 첫 증강 칸(Augment Background)을 복제해 needed개가 될 때까지 늘림
    // 같은 레이아웃(Gun And Augments) 맨 뒤에 붙으므로 기존 칸 뒤로 이어짐 (2팀은 뒤집혀 있어 가운데 쪽으로)
    private static Image[] AddAugmentSlots(Image[] icons, int needed)
    {
        Image templateIcon = icons[0];
        if (templateIcon == null || templateIcon.transform.parent == null) return icons;

        Transform template = templateIcon.transform.parent;
        var result = new List<Image>(icons);
        while (result.Count < needed)
        {
            GameObject clone = Instantiate(template.gameObject, template.parent);
            clone.name = $"{template.name}_{result.Count}";
            Transform icon = clone.transform.Find(templateIcon.name);
            result.Add(icon != null ? icon.GetComponent<Image>() : null);
        }
        return result.ToArray();
    }

    // 증강 아이콘의 부모(Augment Background: 거품 배경 + 테두리)를 얻은 증강이 있을 때만 보이게 함
    // 증강은 얻은 순서대로 앞 칸부터 채워지므로 꺼진 칸은 항상 뒤쪽 → 레이아웃에서 빠져도 앞 칸 위치는 그대로
    private static void SetAugmentBackground(Image icon, bool visible)
    {
        if (icon == null || icon.transform.parent == null) return;
        GameObject background = icon.transform.parent.gameObject;
        if (background.activeSelf != visible)
            background.SetActive(visible);
    }

    private static void SetIcon(Image image, Sprite sprite)
    {
        if (image == null) return;
        image.enabled = sprite != null;
        if (sprite == null || image.sprite == sprite) return;
        image.sprite = sprite;
        image.preserveAspect = true;
    }

    private static float SlotAlpha(int index) => 1f - index * 0.75f; // 맨 앞은 진하게, 뒤 칸은 흐리게

    private void Apply(Slot[] slots, List<Entity> members)
    {
        // 지난 프레임 슬롯별 플레이어 (순서가 바뀌면 어느 칸에서 왔는지 찾으려고 먼저 복사)
        if (prevSlotEntities.Length < slots.Length) prevSlotEntities = new Entity[slots.Length];
        for (int i = 0; i < slots.Length; i++)
            prevSlotEntities[i] = slots[i].group != null ? GetSlotMotion(slots[i].group).entity : null;

        for (int i = 0; i < slots.Length; i++)
        {
            Entity entity = i < members.Count ? members[i] : null;
            ref Slot slot = ref slots[i]; // 증강 칸이 늘어나면 배열에 그대로 반영되도록 참조로

            if (slot.group != null)
                ApplySlotMotion(slots, i, entity);

            if (slot.maxHealthBarText != null)
                slot.maxHealthBarText.text = entity?.Stats.MaxHealth.ToString("#");
            
            ApplyGunAndAugments(ref slot, entity, showTooltip: i == 0);

            if (slot.healthBar == null)
            {
                if (slot.healthBarText != null)
                    slot.healthBarText.text = entity?.Stats.Health.ToString("#");
                continue;
            }

            ApplyHealth(ref slot, entity, front: i == 0);
        }
    }

    // 슬롯 순서가 바뀌면 회전목마처럼 돌며 자리를 바꿈
    // 앞으로 오는 칸은 화면 안쪽으로 크게 돌며 커지고, 뒤로 가는 칸은 반대쪽(화면 바깥쪽)으로 돌며 작아짐
    private void ApplySlotMotion(Slot[] slots, int index, Entity entity)
    {
        CanvasGroup group = slots[index].group;
        SlotMotion m = GetSlotMotion(group);
        RectTransform rect = (RectTransform)group.transform;

        if (m.entity != entity)
        {
            int from = entity != null ? System.Array.IndexOf(prevSlotEntities, entity, 0, slots.Length) : -1;
            if (from >= 0 && from != index && slots[from].group != null)
            {
                SlotMotion fromMotion = GetSlotMotion(slots[from].group);
                m.fromPos = fromMotion.basePos;
                m.fromAlpha = SlotAlpha(from);
                m.promote = index < from;
                m.elapsed = 0f;
            }
            else
            {
                m.elapsed = slotMoveDuration; // 새로 들어온 플레이어 등 → 바로 제자리
            }
            m.entity = entity;
        }

        float targetAlpha = entity != null ? SlotAlpha(index) : 0f;
        if (m.elapsed < slotMoveDuration && entity != null)
        {
            m.elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(m.elapsed / slotMoveDuration);
            float ease = t * t * (3f - 2f * t); // 가운데서 가장 빠르게 도는 SmoothStep
            float arc = Mathf.Sin(t * Mathf.PI); // 0 → 1(가장 멀리 돎) → 0

            // 화면 안쪽 방향 (왼쪽 팀은 +X, 오른쪽 팀은 -X). 앞으로 오는 칸은 안쪽, 뒤로 가는 칸은 바깥쪽으로 돎
            float inward = rect.anchorMin.x < 0.5f ? 1f : -1f;
            float side = m.promote ? inward : -inward;
            Vector2 orbit = new Vector2(side * slotOrbitRadius * arc, -slotOrbitRadius * 0.35f * arc);
            rect.anchoredPosition = Vector2.LerpUnclamped(m.fromPos, m.basePos, ease) + orbit;

            // 앞으로 오는 칸은 가까워지듯 커지고, 뒤로 가는 칸은 멀어지듯 작아짐
            float scale = m.promote
                ? Mathf.Lerp(slotPromoteScale, 1f, ease) + slotOrbitScale * arc
                : 1f - slotOrbitScale * arc;
            rect.localScale = m.baseScale * scale;
            group.alpha = Mathf.Lerp(m.fromAlpha, targetAlpha, ease);
            m.moving = true;
        }
        else
        {
            group.alpha = targetAlpha;
            if (m.moving)
            {
                m.moving = false;
                rect.anchoredPosition = m.basePos;
                rect.localScale = m.baseScale;
            }
        }
    }

    private SlotMotion GetSlotMotion(CanvasGroup group)
    {
        if (slotMotions.TryGetValue(group, out SlotMotion motion)) return motion;

        var rect = (RectTransform)group.transform;
        motion = new SlotMotion { basePos = rect.anchoredPosition, baseScale = rect.localScale, elapsed = float.MaxValue };
        slotMotions[group] = motion;
        return motion;
    }

    // 플레이어 한 명의 체력 연출 값 갱신: 흰 잔상, 회복 잔상, 피격/회복 번쩍임, 흔들림, 숫자 롤링
    // roundReset: 라운드 시작 카운트다운 중(체력이 다시 채워지는 때, 행동 불가)엔 연출 없이 바로 맞춤
    private void UpdateAnim(Entity entity, bool roundReset)
    {
        float dt = Time.deltaTime;
        float health = entity.IsDead ? 0f : entity.Stats.Health;
        float ratio = entity.IsDead ? 0f : Mathf.Clamp01(entity.Stats.Health / Mathf.Max(entity.Stats.MaxHealth, 1f));

        // 부활(라운드 준비로 체력 가득·위치 이동)도 회복 연출 없이 바로 맞춤
        if (!anims.TryGetValue(entity, out HealthAnim a) || roundReset || a.reviveCount != entity.ReviveCount)
        {
            a ??= new HealthAnim();
            anims[entity] = a;
            a.reviveCount = entity.ReviveCount;
            a.ratio = a.main = a.delay = ratio;
            a.health = a.shownHealth = health;
            a.delayHold = a.flash = a.healFlash = a.shake = 0f;
            return;
        }

        float lost = a.ratio - ratio;
        if (lost > 0.0001f) // 이번 프레임에 맞음
        {
            a.delayHold = delayHoldTime; // 연속으로 맞으면 잔상 대기 시간을 다시 셈
            a.flash = flashDuration;
            if (lost >= shakeDamageRatio)
            {
                a.shake = shakeDuration;
                a.shakePower = shakeStrength * Mathf.Min(lost / Mathf.Max(shakeDamageRatio, 0.0001f), 2f);
            }
        }
        a.ratio = ratio;
        a.health = health;

        // 체력바: 줄 때는 바로, 늘 때(회복)는 초록 바를 천천히 따라감
        a.main = ratio <= a.main ? ratio : Mathf.MoveTowards(a.main, ratio, healFillSpeed * dt);

        // 흰 잔상: 머물렀다가 천천히 줄어듦. 실제 체력이 잔상보다 많아지면 바로 맞춤
        if (ratio >= a.delay) a.delay = ratio;
        else if (a.delayHold > 0f) a.delayHold -= dt;
        else a.delay = Mathf.MoveTowards(a.delay, ratio, delayDrainSpeed * dt);

        // 숫자 롤링: 실제 체력을 부드럽게 따라감
        a.shownHealth = Mathf.Abs(a.shownHealth - health) < 0.5f
            ? health
            : Mathf.Lerp(a.shownHealth, health, 1f - Mathf.Exp(-numberRollSharpness * dt));

        // 번쩍임/흔들림은 그리는 쪽(ApplyHealth)이 남은 시간을 비율로 쓰고, 시간은 여기서만 줄임
        if (a.flash > 0f) a.flash -= dt;
        if (a.healFlash > 0f) a.healFlash -= dt;
        if (a.shake > 0f) a.shake -= dt;
    }

    // 나간 플레이어(캐릭터가 사라짐)의 연출 값 정리
    private void RemoveStaleAnims()
    {
        staleAnims.Clear();
        foreach (Entity entity in anims.Keys)
        {
            if (entity == null || !entity.Object || !entity.Object.IsValid)
                staleAnims.Add(entity);
        }
        foreach (Entity entity in staleAnims)
            anims.Remove(entity);
        if (focusTarget != null && (!focusTarget.Object || !focusTarget.Object.IsValid))
            focusTarget = null;
    }

    // 슬롯에 그 플레이어의 체력 연출을 그림
    // front: 맨 앞 칸인지. 뒤 칸은 칸 전체가 반투명이라 체력바 밑의 흰 잔상/초록 회복 바가 비쳐 색이 섞이므로 둘 다 끔
    private void ApplyHealth(ref Slot slot, Entity entity, bool front)
    {
        HealthAnim a = entity != null && anims.TryGetValue(entity, out HealthAnim found) ? found : EmptyAnim;
        BarState s = GetBarState(slot.healthBar);
        if (s.entity != entity)
        {
            // 슬롯의 플레이어가 바뀜 → 흔들던 배경은 제자리로 (연출 값은 플레이어를 따라가므로 이어짐)
            s.entity = entity;
            s.shaking = false;
            if (s.shakeTarget != null) s.shakeTarget.anchoredPosition = s.shakeBasePos;
        }

        SetFill(slot.healthBar, a.main);
        SetUnderBar(slot.healHealthBar, a.ratio, front);
        SetUnderBar(slot.delayHealthBar, Mathf.Max(a.delay, a.main), front);

        // 색: 회복 번쩍임(초록) 위에 피격 번쩍임(흰색)을 덮음
        Color color = s.baseColor;
        if (a.healFlash > 0f)
            color = Color.Lerp(color, healFlashColor, a.healFlash / Mathf.Max(healFlashDuration, 0.0001f));
        if (a.flash > 0f)
            color = Color.Lerp(color, flashColor, a.flash / Mathf.Max(flashDuration, 0.0001f));
        slot.healthBar.color = color;

        // 흔들림: 배경째로 흔들고, 시간이 지날수록 약해짐. 끝나면 제자리로
        if (s.shakeTarget != null)
        {
            if (a.shake > 0f)
            {
                s.shaking = true;
                s.shakeTarget.anchoredPosition = s.shakeBasePos
                    + Random.insideUnitCircle * (a.shakePower * a.shake / Mathf.Max(shakeDuration, 0.0001f));
            }
            else if (s.shaking)
            {
                s.shaking = false;
                s.shakeTarget.anchoredPosition = s.shakeBasePos;
            }
        }

        bool roundReset = game.Phase == GamePhase.RoundStart;
        ApplyLowHealth(s, slot.healthBarText, entity == null || roundReset ? 0f : Heartbeat.Danger(a.ratio, lowHealthRatio));

        if (slot.healthBarText != null)
            slot.healthBarText.text = entity == null ? null : a.shownHealth.ToString("#");
    }

    // 위험 상태: 체력바가 심장박동처럼 '쿵-쿵' 커졌다 작아지고, 체력 숫자가 빨개지며 떨림
    // danger: 0이면 연출 없음, 1에 가까울수록(체력이 0에 가까울수록) 세고 빠름
    private void ApplyLowHealth(BarState s, TextMeshProUGUI text, float danger)
    {
        if (s.text != text) // 숫자 칸을 처음 보면 원래 색/위치를 기억
        {
            s.text = text;
            if (text != null)
            {
                s.textBaseColor = text.color;
                s.jitterTarget = text.transform.parent as RectTransform;
                if (s.jitterTarget != null) s.jitterBasePos = s.jitterTarget.anchoredPosition;
            }
        }

        if (danger <= 0f)
        {
            if (!s.lowHealthShown) return;
            // 위험 연출이 끝남 → 원래대로 한 번만 되돌림
            s.lowHealthShown = false;
            s.beatPhase = 0f;
            if (s.shakeTarget != null) s.shakeTarget.localScale = s.baseScale;
            if (s.text != null) s.text.color = s.textBaseColor;
            if (s.jitterTarget != null) s.jitterTarget.anchoredPosition = s.jitterBasePos;
            return;
        }

        s.lowHealthShown = true;
        float beat = Heartbeat.Advance(ref s.beatPhase, danger, Time.deltaTime);

        if (s.shakeTarget != null)
            s.shakeTarget.localScale = s.baseScale * (1f + pulseScale * Mathf.Lerp(0.5f, 1f, danger) * beat);

        if (s.text != null)
            s.text.color = Color.Lerp(s.textBaseColor, lowHealthTextColor, Mathf.Lerp(0.6f, 1f, danger));
        if (s.jitterTarget != null)
            s.jitterTarget.anchoredPosition = s.jitterBasePos + Random.insideUnitCircle * (textJitter * Mathf.Lerp(0.4f, 1f, danger));
    }

    // 체력바 밑에 깔리는 바(흰 잔상, 초록 회복). 맨 앞 칸에서만 보임
    private void SetUnderBar(Image bar, float ratio, bool front)
    {
        if (bar == null) return;
        if (!front)
        {
            bar.enabled = false;
            return;
        }
        if (bar.type != Image.Type.Sliced) bar.enabled = true; // Sliced는 SetFill이 켜고 끔
        SetFill(bar, ratio);
    }

    private BarState GetBarState(Image bar)
    {
        if (barStates.TryGetValue(bar, out BarState state)) return state;

        state = new BarState { baseColor = bar.color };
        if (bar.transform.parent is RectTransform background)
        {
            state.shakeTarget = background;
            state.shakeBasePos = background.anchoredPosition;
            state.baseScale = background.localScale;
        }
        barStates[bar] = state;
        return state;
    }

    // Sliced 이미지는 폭을 줄여서 표시 (둥근 양 끝이 찌그러지지 않음). 기준(pivot) 쪽에서부터 줄어듦
    // 그 밖의 이미지는 fillAmount 사용
    private void SetFill(Image bar, float ratio)
    {
        if (bar.type != Image.Type.Sliced)
        {
            bar.fillAmount = ratio;
            return;
        }

        RectTransform rect = bar.rectTransform;
        if (!fullWidths.TryGetValue(bar, out float fullWidth))
            fullWidths[bar] = fullWidth = rect.rect.width;

        bar.enabled = ratio > 0f;
        rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, fullWidth * ratio);
    }
}
