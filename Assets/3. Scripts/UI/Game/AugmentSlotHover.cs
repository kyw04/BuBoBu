using UnityEngine;
using UnityEngine.EventSystems;

// 상단 플레이어 칸의 증강/총 칸(거품 배경)에 붙음. TeamHealthUI가 매 프레임 표시할 이름/설명을 넘겨줌
// title이 비어 있으면(빈 칸, 기본 총, 뒤쪽 플레이어 칸) 마우스를 올려도 설명이 뜨지 않음
public class AugmentSlotHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    private AugmentTooltip tooltip;
    private string title;
    private string description;
    private Color titleColor;
    private bool hovering;

    public void Set(AugmentTooltip tooltip, string title, string description, Color titleColor)
    {
        if (this.tooltip == tooltip && this.title == title && this.description == description && this.titleColor == titleColor)
            return;

        this.tooltip = tooltip;
        this.title = title;
        this.description = description;
        this.titleColor = titleColor;
        if (hovering) Refresh(); // 올려 둔 채로 내용이 바뀌면 바로 갱신
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        hovering = true;
        Refresh();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        hovering = false;
        if (tooltip != null) tooltip.Hide(this);
    }

    private void OnDisable()
    {
        hovering = false;
        if (tooltip != null) tooltip.Hide(this);
    }

    private void Refresh()
    {
        if (tooltip == null) return;
        if (string.IsNullOrEmpty(title)) tooltip.Hide(this);
        else tooltip.Show(this, title, description, titleColor, (RectTransform)transform);
    }
}
