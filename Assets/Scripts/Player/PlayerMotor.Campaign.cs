using UnityEngine;

namespace DogLife
{
    public sealed partial class PlayerMotor
    {
        public float jumpSpeed = 8;
        [Range(.1f, 1f)] public float jumpReleaseMultiplier = .45f;
        [System.NonSerialized] public bool directionalLocomotion;
        float jumpBuffer, lastGrounded = -10;
        bool jumpHeld, jumping, jumpReleased;

        void ReadCampaignInput() {
            if (!waterMovement) waterMovement = GetComponent<PlayerWaterMovement>();
            if (SkillWindow.BlocksGameplayInput) { MoveInput = Vector2.zero; ReleaseJump(); return; }
            if (!readInput) return;
            if (Cursor.lockState != CursorLockMode.Locked) { MoveInput = Vector2.zero; ReleaseJump(); return; }
            MoveInput = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            // 도끼처럼 이동이 잠긴 공격도 뒤로 입력하면 접근 보정부터 취소합니다.
            if(approachCollider&&Vector3.Dot(MoveDirection,approachDirection)<-.05f)CancelMeleeApproach();
            bool crouchHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C);
            if (!crouchHeld) suppressCrouchUntilRelease = false;
            // Shift와 마우스 우클릭은 같은 대시 조건과 쿨타임을 사용합니다.
            if (Input.GetKeyDown(KeyCode.LeftShift) || Input.GetMouseButtonDown(1)) RequestDash();
            if (AttackMovementLocked) { MoveInput = Vector2.zero; ClearJumpInput(); return; }
            SetCrouching(crouchHeld && !suppressCrouchUntilRelease);
            if (waterMovement && waterMovement.Submerged) waterMovement.AscendHeld = Input.GetKey(KeyCode.Space);
            else if (Input.GetKeyDown(KeyCode.Space)) RequestJump();
            if (!Input.GetKey(KeyCode.Space)) ReleaseJump();
        }
        void RequestCampaignJump() {
            if (waterMovement && waterMovement.Submerged) { waterMovement.AscendHeld = true; return; }
            if (IsKnockedBack || AttackPostureLocked || !StandForAction()) return;
            CancelMeleeApproach();
            jumpHeld = true; jumpBuffer = Time.time + .12f;
        }
        bool CheckCampaignGround(Vector3 origin) {
            if (body.linearVelocity.y > .5f) return false;
            // 가까운 옆면이 먼저 검출되어도 그 아래의 평평한 지지면을 계속 확인합니다.
            foreach (var hit in Physics.SphereCastAll(origin, capsule.radius * .85f, Vector3.down,
                .22f, groundMask.value | 1, QueryTriggerInteraction.Ignore))
                if (hit.normal.y > GroundNormalY && IsGroundCollider(hit.collider)) return true;
            return false;
        }
        void StepCampaignMovement() {
            // 캡슐 하단에서 지면을 검사하고 수직 벽은 바닥에서 제외합니다.
            var b = capsule.bounds;
            var origin = new Vector3(b.center.x, b.min.y + capsule.radius + .08f, b.center.z);
            Grounded = CheckCampaignGround(origin);
            if (Grounded) { lastGrounded = Time.time; jumping = false; }
            var horizontal = IsDashing ? dashDirection * dashSpeed : MoveDirection * moveSpeed * (Crouching ? .5f : 1);
            if(!IsDashing){horizontal*=MovementSlowMultiplier;if(TryGetComponent<RelicCombatEffects>(out var relicEffects))horizontal*=relicEffects.MovementMultiplier;}
            if (TryGetComponent<BubbleDebuff>(out var bubbleDebuff))
                horizontal *= IsDashing ? bubbleDebuff.RollMultiplier : bubbleDebuff.MoveMultiplier;
            if(Grounded&&!IsDashing&&!IsKnockedBack&&!AttackMovementLocked)
                horizontal=WinterIcePatch.ApplySurface(new Vector3(b.center.x,b.min.y,b.center.z),body.linearVelocity,horizontal,Time.fixedDeltaTime);
            if (AttackMovementLocked) horizontal = Vector3.zero;
            if(IsKnockedBack)horizontal=knockbackVelocity*Mathf.Clamp01((knockbackUntil-Time.time)/knockbackDuration);
            horizontal=ResolveMeleeApproach(horizontal);
            horizontal = LimitWallMovement(horizontal);
            var velocity = new Vector3(horizontal.x, body.linearVelocity.y, horizontal.z);
            if (!(waterMovement && waterMovement.Submerged) && !AttackPostureLocked && !Crouching && jumpBuffer > Time.time && Time.time - lastGrounded < .1f) {
                GameAudio.Play("Jump",transform.position,.55f);
                velocity.y = jumpSpeed; jumpBuffer = 0; lastGrounded = -10; Grounded = false;
                jumping = true; jumpReleased = false;
            }
            // 직접 시작한 점프의 상승 중에 한 번만 감속합니다. 재입력으로 공중에서 높이를 늘릴 수 없습니다.
            if (jumping && !jumpHeld && !jumpReleased) {
                if (velocity.y > 0) velocity.y *= Mathf.Clamp(jumpReleaseMultiplier, .1f, 1f);
                jumpReleased = true;
            }
            if (velocity.y <= 0) jumping = false;
            if(waterMovement && waterMovement.Submerged) velocity=waterMovement.ResolveVelocity(velocity);
            body.linearVelocity = velocity;
            // 방향별 걷기는 조준 방향을 유지해야 옆걸음과 뒷걸음이 선택됩니다.
            if (horizontal.sqrMagnitude > .01f && !directionalLocomotion) Face(horizontal);
            if (body.position.y < -12) Respawn();
        }
    }
}
