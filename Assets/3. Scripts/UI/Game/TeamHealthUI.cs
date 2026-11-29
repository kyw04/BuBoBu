using System.Collections.Generic;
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
    // 색(체력바, 총 틴트 등)은 프리팹에 정해 둔 색을 그대로 씀. 여기서는 바꾸지 않음

    private readonly List<Entity> team1 = new();
    private readonly List<Entity> team2 = new();
    private readonly Dictionary<Image, float> fullWidths = new(); // Sliced 체력바의 체력 100% 폭
    private static readonly List<AugmentData> visibleAugments = new(); // 표시할 증강 (매 프레임 재사용)

    // 로컬 플레이어가 맨 앞, 그 외에는 입장 순서
    private static readonly System.Comparison<Entity> BySlotOrder = (a, b) =>
    {
        bool aLocal = a.Object.HasInputAuthority;
        bool bLocal = b.Object.HasInputAuthority;
        if (aLocal != bLocal) return aLocal ? -1 : 1;
        return a.Object.InputAuthority.PlayerId.CompareTo(b.Object.InputAuthority.PlayerId);
    };

    private void Update()
    {
        if (game == null || !game.Object || !game.Object.IsValid) return;

        team1.Clear();
        team2.Clear();
        foreach (Entity entity in game.Players)
        {
            if (entity == null || !entity.Object || !entity.Object.IsValid) continue;
            (entity.Team == 0 ? team1 : team2).Add(entity);
        }
        team1.Sort(BySlotOrder);
        team2.Sort(BySlotOrder);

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

        // 앞 칸부터 채움
        for (int i = 0; i < slot.augmentImages.Length; i++)
        {
            AugmentData augment = i < visibleAugments.Count ? visibleAugments[i] : null;
            SetIcon(slot.augmentImages[i], augment != null ? augment.Icon : null);
            SetAugmentBackground(slot.augmentImages[i], augment != null);
            SetAugmentHover(slot.augmentImages[i], showTooltip ? augment : null, selector);
        }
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

    private void Apply(Slot[] slots, List<Entity> members)
    {
        for (int i = 0; i < slots.Length; i++)
        {
            Entity entity = i < members.Count ? members[i] : null;
            ref Slot slot = ref slots[i]; // 증강 칸이 늘어나면 배열에 그대로 반영되도록 참조로

            if (slot.group != null)
                slot.group.alpha = entity != null ? 1f - i * 0.75f : 0f;
            
            if (slot.maxHealthBarText != null)
                slot.maxHealthBarText.text = entity?.Stats.MaxHealth.ToString("#");
            
            if (slot.healthBarText != null)
                slot.healthBarText.text = entity?.Stats.Health.ToString("#");

            ApplyGunAndAugments(ref slot, entity, showTooltip: i == 0);

            if (slot.healthBar == null) continue;

            SetFill(slot.healthBar, entity == null ? 1f
                : entity.IsDead ? 0f
                : Mathf.Clamp01(entity.Stats.Health / Mathf.Max(entity.Stats.MaxHealth, 1f)));
        }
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
