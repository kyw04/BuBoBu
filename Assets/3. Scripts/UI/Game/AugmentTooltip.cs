using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 상단 플레이어 칸의 증강/총에 마우스를 올리면 뜨는 설명창. Game Canvas에 하나만 두고 AugmentSlotHover가 Show/Hide 호출
public class AugmentTooltip : MonoBehaviour
{
    [SerializeField] private RectTransform panel;        // 실제로 보이는 창 (내용 크기에 맞춰 늘어남)
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text descriptionText;
    [SerializeField] private Vector2 offset = new(0f, -6f); // 증강 칸 아래로 띄우는 거리

    private Object owner; // 지금 창을 띄운 칸 (다른 칸의 Hide가 창을 끄지 않도록)
    private Canvas canvas;

    private void Awake()
    {
        canvas = GetComponentInParent<Canvas>().rootCanvas; // 이 오브젝트에도 정렬용 Canvas가 있어서 최상위 캔버스 기준으로
        panel.gameObject.SetActive(false);
    }

    public void Show(Object source, string title, string description, Color titleColor, RectTransform target)
    {
        owner = source;
        nameText.text = title;
        nameText.color = titleColor;
        descriptionText.text = description;
        descriptionText.gameObject.SetActive(!string.IsNullOrEmpty(description));
        panel.gameObject.SetActive(true);

        // 칸 아래쪽에 붙임. 화면 오른쪽 절반(2팀)이면 오른쪽 끝을 맞춰 화면 밖으로 나가지 않게 함
        var corners = new Vector3[4];
        target.GetWorldCorners(corners); // 0: 왼쪽 아래, 3: 오른쪽 아래
        Vector3 bottomLeft = Vector3.Min(corners[0], corners[3]); // 2팀은 좌우가 뒤집혀 있어 작은 쪽을 왼쪽으로
        Vector3 bottomRight = Vector3.Max(corners[0], corners[3]);
        Vector3 canvasCenter = canvas != null ? canvas.transform.position : new Vector3(Screen.width * 0.5f, 0f);
        bool rightSide = (bottomLeft.x + bottomRight.x) * 0.5f > canvasCenter.x;

        panel.pivot = new Vector2(rightSide ? 1f : 0f, 1f);
        float scale = canvas != null ? canvas.scaleFactor : 1f;
        Vector3 anchor = rightSide ? bottomRight : bottomLeft;
        anchor.y = Mathf.Min(corners[0].y, corners[3].y);
        panel.position = anchor + new Vector3(rightSide ? -offset.x : offset.x, offset.y) * scale;

        LayoutRebuilder.ForceRebuildLayoutImmediate(panel); // 내용이 바뀐 프레임에 바로 크기 맞춤
    }

    public void Hide(Object source)
    {
        if (source != null && source != owner) return;
        owner = null;
        panel.gameObject.SetActive(false);
    }
}
