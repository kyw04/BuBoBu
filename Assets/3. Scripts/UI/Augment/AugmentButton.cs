using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;
using UnityEngine.EventSystems;

[RequireComponent(typeof(Button))]
public class AugmentButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private Image iconImage;      // 증강 아이콘 / 총 베이스
    [SerializeField] private Image iconTintImage;  // 총 틴트 (팀 색). 증강 카드에서는 꺼짐
    [SerializeField] private TMP_Text nameText; // 선택 사항
    [SerializeField] private TMP_Text descriptionText;
    [SerializeField] private Image rankFrame; // 선택 사항: 랭크 프레임 스프라이트를 표시할 카드 배경
    
    [Header("Intro")]
    [SerializeField] private Vector2 introOffset = new Vector2(0f, -1200f); // 제자리 기준 시작 위치(화면 밖)
    [SerializeField] private float introDuration = 0.4f;

    [Header("Select")]
    [SerializeField] private float selectPunchScale = 1.2f;   // 클릭 순간 크기 기준 배율
    [SerializeField] private float selectPunchDuration = 0.12f; // 커질 때/작아질 때 각각
    [SerializeField] private float selectSpinDuration = 0.5f;   // 한 바퀴 + 페이드
    [SerializeField] private float dismissDuration = 0.25f;     // 선택 안 된 카드가 사라지는 시간

    [Header("Reveal (선택 시 추가 획득 증강)")]
    [SerializeField] private float revealFlipDuration = 0.18f; // 반 바퀴(0°↔90°) 뒤집는 시간
    [SerializeField] private float revealHoldDuration = 1f;    // 공개된 증강을 보여주는 시간

    private Button button;
    private RectTransform rect;
    private CanvasGroup group;
    private Tween tween;
    private Tween introTween; // 등장 연출 (선택 시 제자리로 완료시키기 위해 따로 기억)
    private bool canInteract;
    private bool pointerInside; // EventSystem 기준으로 커서가 위에 있는지 (등장 중에도 갱신)
    private bool hovered;       // 지금 커진(호버) 상태인지

    // 패널이 비활성 상태면 Awake가 아직 안 불렸을 수 있으므로 지연 초기화
    public Button Button => button != null ? button : button = GetComponent<Button>();
    public RectTransform Rect => rect != null ? rect : rect = GetComponent<RectTransform>();
    // 카드 전체(자식 포함) 페이드용. 없으면 런타임에 추가
    private CanvasGroup Group => group != null ? group
        : group = TryGetComponent(out CanvasGroup g) ? g : gameObject.AddComponent<CanvasGroup>();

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
        SetTint(null, Color.white);
    }

    // 총 카드: 베이스 위에 팀 색 틴트를 겹쳐서 플레이어가 들 총 모양 그대로 보여줌
    public void SetData(GunData data, Sprite frameSprite, Sprite baseSprite, Sprite tintSprite, Color tintColor)
    {
        if (data == null)
        {
            gameObject.SetActive(false);
            return;
        }

        Set(data.DisplayName, data.Description, baseSprite, frameSprite);
        SetTint(tintSprite, tintColor);
    }

    private void SetTint(Sprite sprite, Color color)
    {
        if (iconTintImage == null) return;
        iconTintImage.sprite = sprite;
        iconTintImage.color = color;
        iconTintImage.enabled = sprite != null;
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

    // 호출 전에 레이아웃이 계산돼 있어야 함 (현재 anchoredPosition = 최종 위치)
    public Sequence PlayIntro(float delay)
    {
        tween?.Kill();
        canInteract = false;
        Vector2 target = Rect.anchoredPosition;
        Rect.anchoredPosition = target + introOffset;
        Rect.localScale = Vector3.one * 0.8f;
        Rect.localEulerAngles = Vector3.zero; // 이전 선택 연출의 회전/투명도 초기화
        Group.alpha = 1f;

        var seq = DOTween.Sequence()
            .SetUpdate(true)
            .SetLink(gameObject, LinkBehaviour.KillOnDisable)
            .AppendInterval(delay)
            .Append(Rect.DOAnchorPos(target, introDuration).SetEase(Ease.OutBack))
            .Join(Rect.DOScale(1f, introDuration).SetEase(Ease.OutBack))
            .OnComplete(OnIntroComplete);

        tween = seq;
        introTween = seq;
        hovered = false;
        return seq;
    }

    private void OnIntroComplete()
    {
        canInteract = true;
        if (pointerInside || IsPointerOver())
            SetHovered(true);
    }

    private void Update()
    {
        if (canInteract && hovered && !pointerInside && !IsPointerOver())
            SetHovered(false);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        pointerInside = true;
        if (canInteract)
            SetHovered(true);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        pointerInside = false;
        if (canInteract)
            SetHovered(false);
    }

    private void SetHovered(bool value)
    {
        if (hovered == value) return;
        hovered = value;

        tween?.Kill();
        tween = DOTween.Sequence()
            .SetUpdate(true)
            .SetLink(gameObject, LinkBehaviour.KillOnDisable)
            .Append(value
                ? Rect.DOScale(1.2f, 0.15f).SetEase(Ease.OutQuad)
                : Rect.DOScale(1f, 0.15f));
    }

    private bool IsPointerOver()
    {
        var pointer = UnityEngine.InputSystem.Pointer.current;
        if (pointer == null) return false;
        Canvas canvas = GetComponentInParent<Canvas>();
        Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        return RectTransformUtility.RectangleContainsScreenPoint(Rect, pointer.position.ReadValue(), cam);
    }

    // 선택된 카드: 커졌다 작아짐 → Y축 기준 왼쪽/오른쪽 중 랜덤으로 한 바퀴 돌면서 서서히 사라짐
    public void PlaySelected(System.Action onComplete)
    {
        StopTween();
        canInteract = false;

        float spin = Random.value < 0.5f ? 360f : -360f; // +: 왼쪽(반시계), -: 오른쪽(시계)
        Vector3 baseScale = Rect.localScale;
        // 사라지던 중(PlayDismiss)에 선택 카드로 바뀐 경우를 위해 회전/투명도 복구
        Rect.localEulerAngles = Vector3.zero;
        Group.alpha = 1f;

        tween = DOTween.Sequence()
            .SetUpdate(true)
            .SetLink(gameObject, LinkBehaviour.KillOnDisable)
            .Append(Rect.DOScale(baseScale * selectPunchScale, selectPunchDuration).SetEase(Ease.OutQuad))
            .Append(Rect.DOScale(Vector3.one, selectPunchDuration).SetEase(Ease.InQuad))
            .Append(Rect.DOLocalRotate(new Vector3(0f, spin, 0f), selectSpinDuration, RotateMode.FastBeyond360).SetEase(Ease.InOutQuad))
            .Join(Group.DOFade(0f, selectSpinDuration).SetEase(Ease.InQuad))
            .OnComplete(() => onComplete?.Invoke());
    }

    // 선택 카드를 Y축으로 뒤집어 추가 획득한 증강을 차례로 보여준 뒤, 한 바퀴 돌며 사라짐
    // 90°(옆면)일 때 내용을 바꿔서 카드가 뒤집히며 새 증강이 드러나는 것처럼 보임
    public void PlayReveal(IReadOnlyList<AugmentData> augments, AugmentDatabase database, System.Action onComplete)
    {
        StopTween();
        canInteract = false;

        var seq = DOTween.Sequence()
            .SetUpdate(true)
            .SetLink(gameObject, LinkBehaviour.KillOnDisable);

        // 아직 보이는 중이면 옆면이 될 때까지 돌림 (이미 사라졌으면 바로 옆면에서 시작)
        if (Group.alpha > 0.01f)
        {
            seq.Append(Rect.DOLocalRotate(new Vector3(0f, 90f, 0f), revealFlipDuration).SetEase(Ease.InQuad))
               .Join(Rect.DOScale(1f, revealFlipDuration));
        }

        for (int i = 0; i < augments.Count; i++)
        {
            AugmentData data = augments[i]; // 리스트는 재사용 버퍼라 지금 꺼내 둠
            bool isLast = i == augments.Count - 1;

            seq.AppendCallback(() =>
                {
                    SetData(data, database);
                    Rect.localEulerAngles = new Vector3(0f, -90f, 0f);
                    Rect.localScale = Vector3.one;
                    Group.alpha = 1f;
                })
               .Append(Rect.DOLocalRotate(Vector3.zero, revealFlipDuration).SetEase(Ease.OutQuad))
               .Append(Rect.DOPunchScale(Vector3.one * 0.1f, 0.2f, 1, 0f))
               .AppendInterval(revealHoldDuration);

            if (!isLast)
                seq.Append(Rect.DOLocalRotate(new Vector3(0f, 90f, 0f), revealFlipDuration).SetEase(Ease.InQuad));
        }

        float spin = Random.value < 0.5f ? 360f : -360f;
        seq.Append(Rect.DOLocalRotate(new Vector3(0f, spin, 0f), selectSpinDuration, RotateMode.FastBeyond360).SetEase(Ease.InOutQuad))
           .Join(Group.DOFade(0f, selectSpinDuration).SetEase(Ease.InQuad))
           .OnComplete(() => onComplete?.Invoke());

        tween = seq;
    }

    // 선택되지 않은 카드: 작아지면서 사라짐
    public void PlayDismiss()
    {
        StopTween();
        canInteract = false;

        tween = DOTween.Sequence()
            .SetUpdate(true)
            .SetLink(gameObject, LinkBehaviour.KillOnDisable)
            .Append(Rect.DOScale(0.6f, dismissDuration).SetEase(Ease.InBack))
            .Join(Group.DOFade(0f, dismissDuration));
    }

    // 등장 도중이면 제자리로 보낸 뒤 정지 (화면 밖에 남은 채로 선택/공개 연출이 시작되지 않도록)
    // 다른 연출은 Complete하면 OnComplete(패널 닫기 등)가 불리므로 그냥 Kill
    private void StopTween()
    {
        if (introTween != null && introTween.IsActive() && tween == introTween)
            introTween.Complete();
        introTween = null;
        tween?.Kill();
    }
    
    void OnDisable()
    {
        tween?.Kill();
        pointerInside = false; // 꺼지면 Exit가 오지 않으므로 초기화
        hovered = false;
    }
}
