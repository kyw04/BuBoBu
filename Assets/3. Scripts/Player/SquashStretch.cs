using UnityEngine;

namespace Player
{
    // 점프할 때 세로로 늘어나고, 착지할 때 납작해졌다가 말랑하게 돌아옴 (순수 연출, 모든 클라이언트)
    // 점프 횟수/땅에 닿음은 PlayerAnimator가 동기화한 값을 봄. 캐릭터 스프라이트(target)만 변형하고 발은 제자리에 둠
    public class SquashStretch : MonoBehaviour
    {
        [SerializeField] private PlayerAnimator animator;
        [SerializeField] private Transform target;          // 변형할 스프라이트 (Player/Sprite)
        [SerializeField] private float footY = -0.9f;       // target 기준 발 위치 (이 높이가 움직이지 않게 위치를 보정)

        [Header("세기")]
        [SerializeField] private float jumpStretch = 0.25f;  // 점프: 세로로 이만큼 늘어남
        [SerializeField] private float landSquash = 0.3f;    // 착지: 세로로 이만큼 줄어듦
        [SerializeField, Range(0f, 1f)] private float volumeKeep = 0.8f; // 세로가 줄면 가로가 이 비율만큼 늘어남
        [SerializeField] private float minAirTime = 0.15f;   // 이만큼 이상 공중에 있다가 내려와야 착지로 봄 (걷다가 땅 판정이 잠깐 끊기는 건 무시)

        [Header("출렁임")]
        [SerializeField] private float frequency = 22f;      // 출렁이는 빠르기 (라디안/초)
        [SerializeField] private float damping = 9f;         // 클수록 빨리 멈춤

        private Entity entity;
        private Vector3 baseScale;
        private Vector3 basePos;
        private float amount;  // +면 세로로 늘어남, -면 납작
        private float elapsed = float.MaxValue;
        private int shownJumpCount;
        private bool wasGrounded = true;
        private float airTime; // 땅에서 떨어진 뒤 지난 시간
        private bool ready;

        private void Awake()
        {
            entity = GetComponentInParent<Entity>();
            if (target != null)
            {
                baseScale = target.localScale;
                basePos = target.localPosition;
            }
        }

        private void LateUpdate()
        {
            if (animator == null || target == null || !animator.Object || !animator.Object.IsValid) return;

            int jumpCount = animator.JumpCount;
            bool grounded = animator.IsGrounded;
            bool dead = entity != null && entity.IsDead;
            if (!ready || dead)
            {
                // 처음이거나 죽어 있으면 연출 없이 상태만 맞춤 (부활 순간 착지로 보지 않도록)
                ready = true;
                shownJumpCount = jumpCount;
                wasGrounded = grounded;
                if (dead) Kick(0f);
            }

            if (!grounded) airTime += Time.deltaTime;

            if (jumpCount != shownJumpCount)
            {
                shownJumpCount = jumpCount;
                Kick(jumpStretch);
            }
            else if (grounded && !wasGrounded && airTime >= minAirTime)
            {
                Kick(-landSquash);
            }
            if (grounded) airTime = 0f;
            wasGrounded = grounded;

            Apply();
        }

        private void Kick(float value)
        {
            amount = value;
            elapsed = 0f;
        }

        private void Apply()
        {
            float y = 0f;
            if (elapsed < 2f)
            {
                elapsed += Time.deltaTime;
                // 감쇠 진동: 처음 값에서 반대로 살짝 넘어갔다가 멈춤
                y = amount * Mathf.Exp(-damping * elapsed) * Mathf.Cos(frequency * elapsed);
            }

            float sy = 1f + y;
            float sx = 1f - y * volumeKeep;
            target.localScale = new Vector3(baseScale.x * sx, baseScale.y * sy, baseScale.z);

            // 발 높이를 고정: 세로가 줄면 그만큼 아래로
            Vector3 pos = target.localPosition;
            pos.y = basePos.y + footY * baseScale.y * (1f - sy);
            target.localPosition = pos;
        }
    }
}
