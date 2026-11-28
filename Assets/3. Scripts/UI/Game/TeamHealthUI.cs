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
        public Image gunImage;         // 지금 들고 있는 총
        public Image[] augmentImages;  // 얻은 증강 아이콘 (얻은 순서, 칸보다 많으면 앞에서부터만 표시)
    }

    [SerializeField] private GameManager game; // 같은 씬의 GameManager
    [SerializeField] private Slot[] team1Slots;
    [SerializeField] private Slot[] team2Slots;
    [SerializeField] private Color team1Color = new(0.3f, 0.6f, 1f);
    [SerializeField] private Color team2Color = new(1f, 0.35f, 0.35f);

    private readonly List<Entity> team1 = new();
    private readonly List<Entity> team2 = new();
    private readonly Dictionary<Image, float> fullWidths = new(); // Sliced 체력바의 체력 100% 폭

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

        Apply(team1Slots, team1, team1Color);
        Apply(team2Slots, team2, team2Color);
    }

    // 총 이미지와 얻은 증강 아이콘. 아이콘이 없는 칸은 꺼서 빈 흰 사각형이 보이지 않게 함
    private static void ApplyGunAndAugments(Slot slot, Entity entity)
    {
        if (slot.gunImage != null)
            SetIcon(slot.gunImage, entity != null && entity.Gun != null ? entity.Gun.DisplaySprite : null);

        if (slot.augmentImages == null) return;

        AugmentSelector selector = null;
        if (entity != null)
            entity.TryGetComponent(out selector);
        int count = selector != null ? selector.AcquiredCount : 0;

        for (int i = 0; i < slot.augmentImages.Length; i++)
        {
            AugmentData augment = i < count ? selector.GetAcquired(i) : null;
            SetIcon(slot.augmentImages[i], augment != null ? augment.Icon : null);
        }
    }

    private static void SetIcon(Image image, Sprite sprite)
    {
        if (image == null) return;
        image.enabled = sprite != null;
        if (sprite == null || image.sprite == sprite) return;
        image.sprite = sprite;
        image.preserveAspect = true;
    }

    private void Apply(Slot[] slots, List<Entity> members, Color color)
    {
        for (int i = 0; i < slots.Length; i++)
        {
            Entity entity = i < members.Count ? members[i] : null;
            Slot slot = slots[i];

            if (slot.group != null)
                slot.group.alpha = entity != null ? 1f - i * 0.75f : 0f;
            
            if (slot.maxHealthBarText != null)
                slot.maxHealthBarText.text = entity?.Stats.MaxHealth.ToString("#");
            
            if (slot.healthBarText != null)
                slot.healthBarText.text = entity?.Stats.Health.ToString("#");

            ApplyGunAndAugments(slot, entity);

            if (slot.healthBar == null) continue;

            slot.healthBar.color = color;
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
