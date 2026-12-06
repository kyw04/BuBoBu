using System.Collections.Generic;
using Fusion;
using UnityEngine;

// 플레이어 프리팹에 붙음. 서버가 선택지를 Networked로 내려주고, 클라이언트는 RPC로 고른 슬롯만 보냄
[RequireComponent(typeof(PlayerStats))]
public class AugmentSelector : NetworkBehaviour, IInputAuthorityGained
{
    public const int ChoiceCount = 3;
    public const int MaxAcquired = 32; // 화면 표시용으로 기록하는 얻은 증강 최대 개수 (넘으면 기록만 안 하고 효과는 적용됨)

    [SerializeField] private AugmentDatabase database;
    [SerializeField] private bool offerOnSpawn = true; // 테스트용: 스폰 즉시 증강 선택

    [Networked, Capacity(ChoiceCount)] private NetworkArray<int> Choices => default;
    [Networked] public NetworkBool IsChoosing { get; private set; }
    [Networked] public AugmentRank CurrentRank { get; private set; } // 지금 고르는 선택지의 랭크
    [Networked] public NetworkBool IsGunChoice { get; private set; } // true면 선택지가 증강이 아니라 총 (GunDatabase 인덱스)
    [Networked] public int AugmentCount { get; private set; }        // 이번 게임에서 받은 증강 수 = 다음 랭크 순번
    [Networked, Capacity(MaxAcquired)] private NetworkArray<int> AcquiredIds => default; // 얻은 증강의 database 인덱스 (얻은 순서)
    [Networked] private int AcquiredTotal { get; set; }
    [Networked] public int SelectedSlot { get; private set; } // 이번 선택에서 실제 적용된 슬롯 (시간 초과 랜덤 포함), 없으면 -1

    private Gun gun;
    private AugmentManager augmentManager; // 서버 전용: 획득한 증강의 트리거 관리
    private AugmentUI ui;
    private ChangeDetector changes;
    private readonly int[] pickBuffer = new int[ChoiceCount];
    private int acquiredBeforeChoice; // 클라이언트 전용: 선택지를 받았을 때의 AcquiredTotal
    private readonly List<AugmentData> grantedBuffer = new List<AugmentData>();

    public AugmentDatabase Database => database;
    public GunDatabase GunDatabase => gun != null ? gun.Database : null;
    public Gun Gun => gun;
    public int GetChoice(int slot) => Choices[slot];

    // 지금까지 얻은 증강 (얻은 순서). 클라이언트에도 동기화되므로 화면 표시에 사용
    public int AcquiredCount => AcquiredTotal;
    public AugmentData GetAcquired(int index) => database != null ? database.Get(AcquiredIds[index]) : null;

    public override void Spawned()
    {
        gun = GetComponentInChildren<Gun>();
        augmentManager = new AugmentManager(GetComponent<Entity>());

        if (HasStateAuthority && offerOnSpawn)
            OfferAugments();

        if (HasInputAuthority)
            SetupLocalUI();
    }

    // 게임 중에 나갔다가 다시 들어와 이 캐릭터를 다시 조종하게 됐을 때도 선택 UI를 연결
    public void InputAuthorityGained()
    {
        if (ui == null)
            SetupLocalUI();
    }

    private void SetupLocalUI()
    {
        ui = FindAnyObjectByType<AugmentUI>(FindObjectsInactive.Include);
        changes = GetChangeDetector(ChangeDetector.Source.SimulationState);
        RefreshUI();
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        if (ui != null)
            ui.Hide();
    }

    public override void Render()
    {
        if (changes == null) return;

        foreach (var _ in changes.DetectChanges(this))
        {
            RefreshUI();
            break;
        }
    }

    // 서버 전용: 선택지를 뽑아 선택 상태로 전환
    // 일반 증강은 미리 뽑아둔 랭크 순서에서 이번 차례 랭크를 보고 그 랭크 증강 중에서 뽑음
    // gunChoice면 증강 대신 총 중에서 뽑음 (총 목록이 비어 있으면 일반 증강)
    // rank를 주면 랭크 순서 대신 그 랭크에서 뽑음 (라운드 후 진 팀/이긴 팀 증강)
    public void OfferAugments(bool gunChoice = false, AugmentRank? rank = null)
    {
        if (!HasStateAuthority) return;

        GunDatabase guns = GunDatabase;
        IsGunChoice = gunChoice && guns != null && guns.Count > 0;

        if (IsGunChoice)
        {
            guns.PickRandom(pickBuffer);
        }
        else
        {
            GameManager game = GameManager.Get(Runner);
            CurrentRank = rank ?? (game != null ? game.GetAugmentRank(AugmentCount) : database.RollRank());
            database.PickRandom(CurrentRank, pickBuffer);
        }

        for (int i = 0; i < ChoiceCount; i++)
            Choices.Set(i, pickBuffer[i]);

        SelectedSlot = -1;
        IsChoosing = true;
    }

    // 서버 전용: 게임이 끝나 로비로 돌아갈 때 증강 순번 초기화
    public void ResetAugments()
    {
        if (!HasStateAuthority) return;

        AugmentCount = 0;
        AcquiredTotal = 0;
        SelectedSlot = -1;
        IsChoosing = false;
        augmentManager.Clear();
        IsGunChoice = false;
        if (gun != null)
            gun.ResetGun();
    }

    // 클라이언트(로컬 플레이어)가 UI에서 호출
    public void Select(int slot)
    {
        if (!HasInputAuthority || !IsChoosing) return;
        RPC_Select(slot);
    }

    // 서버 전용: 제한 시간 초과 시 남은 선택지 중 하나를 자동 적용
    public void SelectRandom()
    {
        if (!HasStateAuthority || !IsChoosing) return;

        int valid = 0;
        for (int i = 0; i < ChoiceCount; i++)
            if (Choices[i] >= 0) valid++;

        if (valid == 0)
        {
            IsChoosing = false;
            return;
        }

        ApplyChoice(Random.Range(0, valid));
    }

    // 서버 전용: 선택지와 상관없이 증강을 바로 획득 (무작위 증강 효과 등)
    // 랭크 순번(AugmentCount)은 늘리지 않음
    public AugmentData GrantAugment(int index)
    {
        if (!HasStateAuthority) return null;

        AugmentData augment = database.Get(index);
        if (augment == null) return null;

        augmentManager.Add(augment);
        RecordAcquired(index);
        return augment;
    }

    // 서버 전용: 얻은 증강을 화면 표시용으로 기록 (클라이언트에 동기화됨)
    private void RecordAcquired(int index)
    {
        if (AcquiredTotal >= MaxAcquired) return;
        AcquiredIds.Set(AcquiredTotal, index);
        AcquiredTotal++;
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    private void RPC_Select(int slot) => ApplyChoice(slot);

    private void ApplyChoice(int slot)
    {
        if (!IsChoosing) return;
        if (slot < 0 || slot >= ChoiceCount) return;

        if (Choices[slot] < 0) return;

        if (IsGunChoice)
        {
            gun.SetGun(Choices[slot]);
        }
        else
        {
            AugmentData augment = database.Get(Choices[slot]);
            if (augment == null) return;

            augmentManager.Add(augment); // trigger → condition → effect
            RecordAcquired(Choices[slot]);
        }

        AugmentCount++;
        SelectedSlot = slot;
        IsChoosing = false;
    }

    private void RefreshUI()
    {
        if (ui == null) return;

        if (IsChoosing)
        {
            acquiredBeforeChoice = AcquiredTotal; // 고르는 동안엔 변하지 않음
            ui.Show(this);
        }
        else
        {
            // 적용된 카드에 선택 연출 (내가 클릭한 게 아니어도) + 선택 시 추가로 얻은 증강 공개
            ui.Hide(SelectedSlot, CollectGranted());
        }
    }

    // 이번 선택으로 "추가로" 얻은 증강 (무작위 증강 효과 등)
    // ApplyChoice에서 augmentManager.Add(OnSelect 트리거 → GrantAugment)가 먼저 기록되고,
    // 고른 증강은 마지막에 기록되므로 [선택 전 개수, 마지막 - 1] 구간이 추가 획득분
    private List<AugmentData> CollectGranted()
    {
        grantedBuffer.Clear();
        if (SelectedSlot < 0 || IsGunChoice || database == null) return grantedBuffer;

        int last = AcquiredTotal - 1;
        if (last <= acquiredBeforeChoice) return grantedBuffer;      // 추가 획득 없음
        if (AcquiredIds[last] != Choices[SelectedSlot]) return grantedBuffer; // 기록 한도 초과 등으로 순서를 믿을 수 없음

        for (int i = acquiredBeforeChoice; i < last; i++)
        {
            AugmentData augment = database.Get(AcquiredIds[i]);
            if (augment != null)
                grantedBuffer.Add(augment);
        }
        return grantedBuffer;
    }
}
