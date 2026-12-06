using Fusion;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Player
{
    // Runs after PlayerInputReader (-100) so Move/AimPoint are current this tick.
    // The gun is not a facing target: Gun rotates itself toward AimPoint (see Gun.Aim).
    [RequireComponent(typeof(Rigidbody2D))]
    [RequireComponent(typeof(PlayerInputReader))]
    [RequireComponent(typeof(IMoveStat))]
    [DefaultExecutionOrder(-50)]
    public class PlayerMovement : NetworkBehaviour
    {
        [SerializeField] private float moveAcceleration = 50f;
        [SerializeField] private float gravity = -20f;
        [SerializeField] private Transform groundCheck;
        [SerializeField] private float groundCheckRadius = 0.15f;
        [SerializeField] private LayerMask groundLayer;
        [SerializeField] private SpriteRenderer spriteRenderer;
        // maxFallSpeed * Runner.DeltaTime must stay below groundCheckRadius to avoid tunneling through the ground on landing.
        [SerializeField, Min(0f)] private float maxFallSpeed = 8f;
        [SerializeField] private Transform[] facingTargets;
        // 몸 옆을 검사해 벽을 판정할 때 발에서 이만큼 위부터 봄. 이보다 낮은 턱(타일 이음새 등)은 벽으로 보지 않고 넘어감
        [SerializeField, Min(0f)] private float wallStepTolerance = 0.15f;
        [SerializeField, Min(0.01f)] private float wallCheckDistance = 0.05f; // 몸 옆으로 검사하는 두께

        [Header("Ground Tiles")]
        [SerializeField] private TileBase waterTile; // 밟으면 미끄러짐
        [SerializeField] private TileBase cloudTile; // 밟으면 자동으로 높이 튕김
        [SerializeField, Range(0f, 1f)] private float waterAccelerationMultiplier = 0.15f; // 물 위에서 가속/감속 비율 (낮을수록 미끄러움)
        [SerializeField, Min(0f)] private float cloudJumpMultiplier = 1.5f; // 구름 점프력 = 점프력 x 이 값

        [Header("Effects")]
        [SerializeField] private EffectData jumpEffect;
        [SerializeField] private EffectData moveEffect; // 땅에서 이동 중 일정 간격으로 재생 (발소리·먼지)
        [SerializeField, Min(0.05f)] private float moveEffectInterval = 0.3f;
        [SerializeField, Min(0f)] private float moveEffectMinSpeed = 0.5f;

        [Networked] private NetworkBool IsFacingLeft { get; set; }

        private Rigidbody2D rb;
        private PlayerInputReader inputReader;
        private PlayerAnimator animator;
        private IMoveStat stat;
        private StatusEffects status; // 감속·스턴 (없으면 무시)

        // 이번 공중에서 쓴 점프 횟수. 클라이언트가 다시 계산(resimulation)할 때 함께 되돌려지도록 네트워크 상태로 둠
        [Networked] private int JumpingCount { get; set; }
        private float[] facingTargetBaseX;
        private CapsuleCollider2D bodyCollider;
        private int shownJumpCount;
        private float moveEffectTimer;
        private readonly Collider2D[] groundHits = new Collider2D[4];
        private readonly Collider2D[] bubbleHits = new Collider2D[8];
        private readonly Bullet[] steppedBubbles = new Bullet[8];
        private ContactFilter2D bubbleFilter;
        private Entity entity;
        private PhysicsMaterial2D slipperyMaterial; // 물 위·공중에서 쓰는 마찰 0 재질
        private PhysicsMaterial2D defaultMaterial;

        private enum GroundTile { None, Water, Cloud }

        public Transform Foot => groundCheck;
        // 서버는 방마다 별도 물리 씬을 쓰므로(Multi-Peer) 전역 Physics2D 대신 러너의 물리 씬으로 검사
        public bool IsGrounded => Runner.GetPhysicsScene2D().OverlapCircle(groundCheck.position, groundCheckRadius, groundLayer);
        // 땅에 닿아 있고 올라가는 중이 아님 (점프 직후 아직 발이 땅 근처인 경우는 공중으로 봄)
        public bool IsOnGround => IsGrounded && rb.linearVelocity.y <= 0.01f;

        public override void Spawned()
        {
            rb = GetComponent<Rigidbody2D>();
            rb.gravityScale = gravity / Physics2D.gravity.y;
            bodyCollider = GetComponent<CapsuleCollider2D>();
            defaultMaterial = rb.sharedMaterial;
            slipperyMaterial = new PhysicsMaterial2D("Slippery") { friction = 0f, bounciness = 0f };
            bubbleFilter = new ContactFilter2D { useTriggers = true }; // 거품(총알)은 트리거
            entity = GetComponent<Entity>();

            inputReader = GetComponent<PlayerInputReader>();
            animator = GetComponentInChildren<PlayerAnimator>();
            stat = GetComponent<IMoveStat>();
            status = GetComponent<StatusEffects>();
            shownJumpCount = animator.JumpCount; // 입장 시점 이전 점프는 연출하지 않음

            facingTargetBaseX = new float[facingTargets.Length];
            for (int i = 0; i < facingTargets.Length; i++)
                facingTargetBaseX[i] = Mathf.Abs(facingTargets[i].localPosition.x);
            ApplyFacing();
        }

        public override void FixedUpdateNetwork()
        {
            if (!inputReader.HasInput) return;

            bool stunned = status != null && status.IsStunned;
            bool grounded = IsOnGround;
            float moveX = stunned ? 0f : inputReader.Move.x; // 스턴 중에는 움직이지 못함 (중력은 그대로)
            float wallSide = 0f; // 막고 있는 벽의 방향 (오른쪽 1, 왼쪽 -1, 없으면 0)
            if (IsBlockedBySide(moveX))
            {
                wallSide = Mathf.Sign(moveX);
                moveX = 0f; // 벽 쪽으로 미는 힘이 마찰로 작용해 벽에 붙거나 모서리를 타고 오르지 않도록 입력 무시
            }

            GroundTile groundTile = grounded ? GetGroundTile() : GroundTile.None;
            bool onWater = groundTile == GroundTile.Water;
            ApplySlippery(onWater || !grounded); // 공중에서는 마찰 0: 벽·모서리에 마찰로 붙어 체공하지 않도록. 땅에서는 기본 마찰로 멈춤

            float moveSpeed = Mathf.Max(0f, stat.MoveSpeed - (status != null ? status.CurrentSlow : 0f)); // 감속 적용
            float speedDiff = moveX * moveSpeed - rb.linearVelocity.x;
            // 벽에서 미끄러져 떨어지는 중에 감속 힘이 다시 벽 쪽으로 밀어 모서리에 붙지 않도록, 벽 쪽 힘은 주지 않음
            if (speedDiff * wallSide > 0f)
                speedDiff = 0f;
            float acceleration = onWater ? moveAcceleration * waterAccelerationMultiplier : moveAcceleration; // 물 위에서는 천천히 붙고 천천히 멈춤
            rb.AddForce(Vector2.right * (speedDiff * acceleration), ForceMode2D.Force);
            animator.MoveSpeed = Mathf.Abs(rb.linearVelocity.x);

            if (grounded)
                JumpingCount = 0;

            if (groundTile == GroundTile.Cloud)
            {
                // 구름에 닿으면 입력과 상관없이 높이 튕김. 튕긴 점프는 점프 횟수를 쓰지 않음
                grounded = false;
                Jump(cloudJumpMultiplier);
                JumpingCount = 0;
            }
            else if (!stunned && TryStepOnBubbles())
            {
                // 같은 팀 거품을 밟으면 점프. 서버와 클라이언트가 같은 판정을 해서 클라이언트도 점프를 예측함
                grounded = false;
                Jump();
            }
            else if (!stunned && inputReader.JumpPressed && JumpingCount < stat.JumpCount)
            {
                grounded = false;
                Jump();
            }
            animator.IsGrounded = grounded;

            if (rb.linearVelocity.y < -maxFallSpeed)
                rb.linearVelocity = new Vector2(rb.linearVelocity.x, -maxFallSpeed);

            float aimOffsetX = inputReader.AimPoint.x - transform.position.x;
            if (aimOffsetX != 0f)
                IsFacingLeft = aimOffsetX < 0f;
            ApplyFacing();
        }

        // 이동 방향 몸 옆(발보다 조금 위 ~ 머리)에 지형이 있으면 벽으로 봄.
        // 접촉 노멀로 판정하면 둥근 캡슐 아래쪽이 타일 모서리에 닿을 때 노멀이 비스듬해서 벽으로 안 잡히고,
        // 그대로 밀면 모서리를 타고 오르거나 마찰로 붙어 공중에 멈춤
        private bool IsBlockedBySide(float moveX)
        {
            if (moveX == 0f || bodyCollider == null) return false;

            // 다시 계산(resimulation) 중에는 콜라이더 bounds가 갱신되지 않았을 수 있어 rb 위치로 계산
            // 크기 스탯으로 캐릭터 크기(스케일)가 바뀌므로 실제 콜라이더 크기로 계산. 원래 크기로 계산하면 작아졌을 때 검사 박스가 발밑 바닥까지 내려가 항상 벽으로 잡혀 움직이지 못함
            Vector2 scale = new Vector2(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.y));
            Vector2 center = rb.position + Vector2.Scale(bodyCollider.offset, scale);
            Vector2 half = Vector2.Scale(bodyCollider.size, scale) * 0.5f;
            float bottom = center.y - half.y + wallStepTolerance;
            float top = center.y + half.y;
            float side = Mathf.Sign(moveX);
            Vector2 boxCenter = new Vector2(center.x + side * (half.x + wallCheckDistance * 0.5f), (bottom + top) * 0.5f);
            Vector2 boxSize = new Vector2(wallCheckDistance, top - bottom);
            return Runner.GetPhysicsScene2D().OverlapBox(boxCenter, boxSize, 0f, groundLayer);
        }

        public void Jump() => Jump(1f);

        private void Jump(float powerMultiplier)
        {
            animator.JumpCount++;
            JumpingCount++;
            rb.linearVelocity = new Vector2(rb.linearVelocity.x, 0f);
            rb.AddForce(Vector2.up * (stat.JumpPower * powerMultiplier), ForceMode2D.Impulse);
        }

        // 발밑에 밟을 수 있는 거품이 있으면 true. 서버에서는 밟힌 거품을 터뜨리고 증강 트리거를 알림
        // 올라가는 중에는 밟지 않음 (점프 직후 아직 터지지 않은 거품을 다시 밟아 두 번 튀지 않도록)
        private bool TryStepOnBubbles()
        {
            if (entity == null || rb.linearVelocity.y > 0.01f) return false;

            // 클라이언트가 과거 틱부터 다시 계산할 때 거품 transform은 되돌려지지만 물리 콜라이더는 다음 물리 갱신 전까지 옛 위치에 남음
            // 그대로 검사하면 서버와 1틱 어긋나게 밟으므로, 검사 전에 콜라이더를 지금 transform 위치로 맞춤
            if (!HasStateAuthority)
                Physics2D.SyncTransforms();

            Vector2 foot = groundCheck.position;
            int count = rb.Overlap(bubbleFilter, bubbleHits);
            int stepped = 0;
            for (int i = 0; i < count && stepped < steppedBubbles.Length; i++)
            {
                Bullet bubble = bubbleHits[i].GetComponentInParent<Bullet>();
                if (bubble == null || !bubble.CanBeSteppedBy(entity, foot)) continue;
                if (System.Array.IndexOf(steppedBubbles, bubble, 0, stepped) >= 0) continue; // 콜라이더가 여러 개인 거품
                steppedBubbles[stepped++] = bubble;
            }
            if (stepped == 0) return false;

            if (HasStateAuthority)
            {
                for (int i = 0; i < stepped; i++)
                    steppedBubbles[i].OnStepped(entity);
            }
            System.Array.Clear(steppedBubbles, 0, stepped);
            return true;
        }

        // 발밑 타일 종류. 발 가운데 칸을 먼저 보고, 없으면 발 양 끝 칸을 봄
        private GroundTile GetGroundTile()
        {
            if (waterTile == null && cloudTile == null) return GroundTile.None;

            int count = Runner.GetPhysicsScene2D().OverlapCircle(groundCheck.position, groundCheckRadius, groundHits, groundLayer);
            Vector3 foot = groundCheck.position + Vector3.down * groundCheckRadius;
            for (int i = 0; i < count; i++)
            {
                Tilemap tilemap = groundHits[i].GetComponent<Tilemap>();
                if (tilemap == null) continue;

                GroundTile result = GetTileAt(tilemap, foot);
                if (result == GroundTile.None) result = GetTileAt(tilemap, foot + Vector3.left * groundCheckRadius);
                if (result == GroundTile.None) result = GetTileAt(tilemap, foot + Vector3.right * groundCheckRadius);
                if (result != GroundTile.None) return result;
            }
            return GroundTile.None;
        }

        private GroundTile GetTileAt(Tilemap tilemap, Vector3 worldPosition)
        {
            TileBase tile = tilemap.GetTile(tilemap.WorldToCell(worldPosition));
            if (tile == null) return GroundTile.None;
            if (tile == cloudTile) return GroundTile.Cloud;
            if (tile == waterTile) return GroundTile.Water;
            return GroundTile.None;
        }

        // 물 위와 공중에서는 마찰을 없앰
        private void ApplySlippery(bool slippery)
        {
            PhysicsMaterial2D material = slippery ? slipperyMaterial : defaultMaterial;
            if (rb.sharedMaterial != material)
                rb.sharedMaterial = material;
        }

        public override void Render()
        {
            ApplyFacing();
            UpdateEffects();
        }

        // 점프 횟수/이동 속도는 PlayerAnimator가 동기화하므로 그 값을 보고 모든 클라이언트에서 연출
        private void UpdateEffects()
        {
            if (animator.JumpCount != shownJumpCount)
            {
                shownJumpCount = animator.JumpCount;
                jumpEffect.Play(groundCheck.position);
            }

            if (!animator.IsGrounded || animator.MoveSpeed < moveEffectMinSpeed)
            {
                moveEffectTimer = 0f;
                return;
            }

            moveEffectTimer -= Time.deltaTime;
            if (moveEffectTimer > 0f) return;

            moveEffectTimer = moveEffectInterval;
            moveEffect.Play(groundCheck.position);
        }

        private void ApplyFacing()
        {
            bool left = IsFacingLeft;
            for (int i = 0; i < facingTargets.Length; i++)
            {
                Transform t = facingTargets[i];
                Vector3 pos = t.localPosition;
                pos.x = left ? -facingTargetBaseX[i] : facingTargetBaseX[i];
                t.localPosition = pos;
                t.localRotation = Quaternion.Euler(0f, left ? 180f : 0f, 0f);
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.darkGreen;
            Gizmos.DrawWireSphere(groundCheck.position, groundCheckRadius);
        }
    }
}
