using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 씬의 Augment Canvas에 붙음. 로컬 플레이어의 AugmentSelector가 찾아서 Show/Hide 호출
public class AugmentUI : MonoBehaviour
{
    [SerializeField] private GameManager game;
    [SerializeField] private GameObject panel;
    [SerializeField] private AugmentButton[] buttons;
    [SerializeField] private Image timeFill;
    [SerializeField] private TMP_Text timeText;
    [SerializeField] private AudioClip selectSound; // 증강을 골랐을 때
    [SerializeField] private Sprite gunFrame; // 총 선택 카드 배경 프레임
    [SerializeField] private float inputBlockDuration = 1f; // 패널이 뜬 직후 오클릭 방지

    private AugmentSelector selector;
    private AugmentSelector pendingTarget; // 배너가 사라지길 기다리는 선택지
    private int pendingFrame;              // 기다리기 시작한 프레임 (네트워크 갱신과 배너 시작 순서에 상관없이 배너가 먼저 뜨도록 2프레임은 기다림)
    private float shownTime;

    // 선택 창이 떠 있는지 (선택 후 카드 연출 중 포함). 상단 증강 칸 획득 연출은 창이 닫힌 뒤에 나옴
    public bool IsOpen => panel != null && panel.activeSelf;
    private bool outroPlaying;
    private int outroSlot = -1; // 선택 연출 중인 카드
    private bool resultReceived;   // 서버의 선택 결과(Hide)를 받았는지
    private bool selectedAnimDone; // 선택 카드 연출이 끝났는지
    private AugmentDatabase database; // 추가 획득 증강 카드의 랭크 프레임용
    private float phaseDuration; // 이번 증강 선택 단계의 전체 시간 (처음 본 남은 시간)
    private bool fillInitialized;
    private float fillFullWidth;
    private Vector2 fillOffsetMax;

    private void Awake()
    {
        for (int i = 0; i < buttons.Length; i++)
        {
            int slot = i;
            buttons[i].Button.onClick.AddListener(() => OnClickSlot(slot));
        }

        Hide();
    }

    private void Update()
    {
        if (pendingTarget != null && Time.frameCount - pendingFrame >= 2 && !RoundResultBannerUI.AnyPlaying)
        {
            if (pendingTarget.IsChoosing) ShowNow(pendingTarget);
            else pendingTarget = null; // 기다리는 사이 시간 초과 등으로 이미 선택이 끝남
        }

        if (timeText == null)
            return;

        bool playing = game != null && game.Object && game.Object.IsValid && game.Phase == GamePhase.AugmentSelect;
        if (!playing)
        {
            phaseDuration = 0f;
            return;
        }

        float remaining = game.RemainingTime;
        phaseDuration = Mathf.Max(phaseDuration, remaining);

        timeText.text = $"증강 선택까지 {Mathf.CeilToInt(remaining)}초 남음";

        if (timeFill != null)
            SetTimeFill(phaseDuration > 0f ? Mathf.Clamp01(remaining / phaseDuration) : 0f);
    }

    // Sliced 이미지는 폭을 줄여서 표시 (둥근 양 끝이 찌그러지지 않음). 왼쪽 끝은 고정, 오른쪽에서 왼쪽으로 줄어듦
    // 그 밖의 이미지는 fillAmount 사용
    private void SetTimeFill(float ratio)
    {
        if (timeFill.type != Image.Type.Sliced)
        {
            timeFill.fillAmount = ratio;
            return;
        }

        RectTransform rect = timeFill.rectTransform;
        if (!fillInitialized)
        {
            fillInitialized = true;
            fillFullWidth = rect.rect.width;
            fillOffsetMax = rect.offsetMax;
        }

        timeFill.enabled = ratio > 0f;
        rect.offsetMax = new Vector2(fillOffsetMax.x - fillFullWidth * (1f - ratio), fillOffsetMax.y);
    }

    // 라운드 승리/패배 배너가 떠 있으면 사라진 뒤에 창을 띄움 (이미 열려 있는 창을 갱신할 때는 바로)
    // 배너는 라운드가 끝난 프레임의 Update에서 시작되므로, 새로 여는 창은 항상 다음 Update까지 미뤄서 확인함
    public void Show(AugmentSelector target)
    {
        if (!panel.activeSelf)
        {
            if (pendingTarget == null) pendingFrame = Time.frameCount;
            pendingTarget = target;
            return;
        }
        ShowNow(target);
    }

    private void ShowNow(AugmentSelector target)
    {
        pendingTarget = null;
        // 선택 연출 도중 새 선택지가 오면 연출을 끊고 바로 보여줌
        StopOutro();
        selector = target;
        database = target.Database;

        if (selector.IsGunChoice)
            ShowGuns();
        else
            ShowAugments();

        // 이미 열려 있는 상태에서 갱신될 때는 차단 시간을 다시 시작하지 않음
        if (!panel.activeSelf)
            shownTime = Time.unscaledTime;

        panel.SetActive(true);
        PlayIntro();
    }

    private void PlayIntro()
    {
        Canvas.ForceUpdateCanvases();
        if (buttons.Length > 0 && buttons[0].transform.parent is RectTransform group)
            LayoutRebuilder.ForceRebuildLayoutImmediate(group);

        int order = 0;
        foreach (var btn in buttons)
        {
            if (!btn.gameObject.activeSelf)
                continue;
            btn.PlayIntro(inputBlockDuration / buttons.Length * order);
            order++;
        }
    }

    private void ShowAugments()
    {
        for (int i = 0; i < buttons.Length; i++)
        {
            AugmentData data = i < AugmentSelector.ChoiceCount
                ? selector.Database.Get(selector.GetChoice(i))
                : null;
            buttons[i].SetData(data, selector.Database);
        }
    }

    private void ShowGuns()
    {
        GunDatabase guns = selector.GunDatabase;
        Gun gun = selector.Gun;
        // 틴트는 고르는 플레이어의 팀 색 (손에 든 총과 같은 색)
        Color tintColor = Color.white;
        Player.PlayerColorTag colorTag = selector.GetComponentInChildren<Player.PlayerColorTag>();
        if (colorTag != null && selector.TryGetComponent(out Entity entity))
            tintColor = colorTag.GetTeamColor(entity.Team);

        for (int i = 0; i < buttons.Length; i++)
        {
            GunData data = guns != null && i < AugmentSelector.ChoiceCount
                ? guns.Get(selector.GetChoice(i))
                : null;
            buttons[i].SetData(data, gunFrame,
                gun != null ? gun.GetBaseSprite(data) : null,
                gun != null ? gun.GetTintSprite(data) : null,
                tintColor);
        }
    }

    public void Hide() => Hide(-1, null);

    // selectedSlot: 서버에서 실제 적용된 슬롯. 유효하면 그 카드에 선택 연출 후 닫힘
    // granted: 선택으로 추가 획득한 증강(무작위 증강 효과 등). 있으면 선택 카드를 뒤집어 차례로 보여줌
    public void Hide(int selectedSlot, IReadOnlyList<AugmentData> granted)
    {
        selector = null;
        pendingTarget = null;

        if (!panel.activeSelf)
        {
            StopOutro();
            return;
        }

        // 같은 결과로 여러 번 불려도(다른 Networked 값 변경) 한 번만 처리
        if (outroPlaying && resultReceived)
            return;

        bool validSlot = selectedSlot >= 0 && selectedSlot < buttons.Length
                         && buttons[selectedSlot].gameObject.activeSelf;

        // 클릭 없이 시간 초과 / 누른 카드와 적용된 카드가 다름(마감 직전 클릭) → 적용된 카드로 연출
        if (validSlot && (!outroPlaying || selectedSlot != outroSlot))
            PlayOutro(selectedSlot);

        resultReceived = true;

        if (!outroPlaying)
        {
            panel.SetActive(false); // 연출할 카드가 없음
            return;
        }

        if (granted != null && granted.Count > 0)
        {
            // 선택 연출을 끊고 카드를 뒤집어 얻은 증강 공개 → 끝나면 닫힘
            buttons[outroSlot].PlayReveal(granted, database, ClosePanel);
            return;
        }

        // 선택 연출이 이미 끝나 서버 결과를 기다리던 중이면 바로 닫음
        if (selectedAnimDone)
            ClosePanel();
    }

    private void OnClickSlot(int slot)
    {
        if (selector == null) return;
        if (Time.unscaledTime - shownTime < inputBlockDuration) return;

        AugmentSelector target = selector;
        selector = null; // 서버 응답 전에 중복 클릭 방지
        resultReceived = false;
        EffectPool.PlayUI(selectSound);
        PlayOutro(slot);
        target.Select(slot);
    }

    private void PlayOutro(int selectedSlot)
    {
        outroPlaying = true;
        outroSlot = selectedSlot;
        selectedAnimDone = false;

        for (int i = 0; i < buttons.Length; i++)
        {
            if (!buttons[i].gameObject.activeSelf)
                continue;

            if (i == selectedSlot)
                buttons[i].PlaySelected(OnSelectedAnimDone);
            else
                buttons[i].PlayDismiss();
        }
    }

    // 선택 카드가 다 사라짐. 서버 결과(추가 획득 증강 여부)를 아직 못 받았으면 기다림
    private void OnSelectedAnimDone()
    {
        selectedAnimDone = true;
        if (resultReceived)
            ClosePanel();
    }

    private void ClosePanel()
    {
        if (!outroPlaying)
            return;

        StopOutro();
        panel.SetActive(false);
    }

    private void StopOutro()
    {
        outroPlaying = false;
        outroSlot = -1;
        resultReceived = false;
        selectedAnimDone = false;
    }
}
