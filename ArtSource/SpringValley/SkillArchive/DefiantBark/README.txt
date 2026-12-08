불굴의 짖음 원본 보관 (2026-12-07)

복구용 프리팹: Assets/Prefabs/SpringValley/Skills/Archive/Shiba_DefiantBark_OriginalPlayer.prefab
기존 코드 원문은 이 폴더의 *.original.cs.txt에 보관합니다.
원본은 0.7초 시전, 최대 체력 20% 보호막 4초, 반경 4m 이동 감속 25% 2초, 재사용 14초입니다.

현재 캐릭터의 동일한 장착 자리는 검 강화로 바뀝니다.
ValleyBarkAnimationPreview.weaponEnhancement 참조가 연결된 캐릭터만 검 강화를 사용합니다.
보관한 원본에는 이 참조가 없으므로 기존 보호막과 감속 로직 및 VFX를 그대로 사용합니다.
보관용 프리팹은 실행 씬에 배치하지 않았습니다.
