using Fusion;
using UnityEngine;

namespace Player
{
    [RequireComponent(typeof(PlayerInputReader))]
    public class PlayerGunController : NetworkBehaviour
    {
        [SerializeField] private Gun gun;
        private PlayerInputReader inputReader;
        private StatusEffects status;

        public override void Spawned()
        {
            inputReader = GetComponent<PlayerInputReader>();
            status = GetComponent<StatusEffects>();
        }

        public override void FixedUpdateNetwork()
        {
            if (!inputReader.HasInput)
                return;

            gun.Aim(inputReader.AimPoint);

            if (!Runner.IsServer)
                return;

            if (status != null && status.IsStunned)
                return; // 스턴 중에는 조준만 하고 쏘거나 장전하지 못함

            // 누르고 있으면 계속 쏨. 실제 발사는 Fire가 발사 간격(쿨다운)/탄약/장전을 보고 결정
            // → 발사 간격이 될 때마다 한 발씩, 장전이 끝나면 다시 이어서 쏨
            if (inputReader.AttackHeld)
                gun.Fire();

            if (inputReader.ReloadPressed)
                gun.Reload();
        }
    }
}
