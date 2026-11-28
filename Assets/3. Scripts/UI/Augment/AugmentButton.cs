using TMPro;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public class AugmentButton : MonoBehaviour
{
    [SerializeField] private Image iconImage;
    [SerializeField] private TMP_Text nameText; // 선택 사항
    [SerializeField] private TMP_Text descriptionText;
    [SerializeField] private Image rankFrame; // 선택 사항: 랭크 프레임 스프라이트를 표시할 카드 배경

    private Button button;

    // 패널이 비활성 상태면 Awake가 아직 안 불렸을 수 있으므로 지연 초기화
    public Button Button => button != null ? button : button = GetComponent<Button>();

    public void SetData(AugmentData data, AugmentDatabase database)
    {
        if (data == null)
        {
            gameObject.SetActive(false);
            return;
        }

        Sprite frameSprite = null;
        if (database != null && database.TryGetRankSetting(data.Rank, out AugmentRankSetting rank))
            frameSprite = rank.frame;
        Set(data.DisplayName, data.Description, data.Icon, frameSprite);
    }

    public void SetData(GunData data, Sprite frameSprite)
    {
        if (data == null)
        {
            gameObject.SetActive(false);
            return;
        }

        Set(data.DisplayName, data.Description, data.Icon, frameSprite);
    }

    private void Set(string displayName, string description, Sprite icon, Sprite frameSprite)
    {
        gameObject.SetActive(true);

        if (iconImage != null)
        {
            iconImage.sprite = icon;
            iconImage.enabled = icon != null;
        }

        if (nameText != null)
            nameText.text = displayName;

        if (descriptionText != null)
            descriptionText.text = description;

        if (rankFrame != null && frameSprite != null)
        {
            rankFrame.sprite = frameSprite;
            rankFrame.type = Image.Type.Simple;
        }

        Button.interactable = true;
    }
}
