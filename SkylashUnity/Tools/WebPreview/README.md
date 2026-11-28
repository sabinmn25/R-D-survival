# WebPreview — 디자인 확인용 미리보기 렌더러

Unity 없이 맵, 캐릭터, HUD의 모습을 브라우저(Three.js)로 확인하는 도구입니다. `ArenaBuilder`, `CharacterRig`, `HUD` 같은 C# 생성 코드를 같은 시드(.NET `System.Random`을 그대로 이식)와 같은 수치로 옮겼습니다. Unity 코드를 고치면 이쪽도 맞춰서 고쳐야 합니다. 이 그림은 **Unity 실행 화면이 아니라 근사 렌더**입니다.

```bash
cd SkylashUnity/Tools/WebPreview
npm install                                   # three.js 0.160 (node_modules는 커밋하지 않음)
PORT=8765 python3 -m http.server 8765 &       # 이 폴더에서 정적 서버
PORT=8765 node shoot.cjs 3 out menu swing     # v=3 장면들을 out/*.png로 저장 (Playwright + Chromium 필요)
```

- `v=1`, `v=2`: 예전 디자인. `v=3`: 현재 디자인(`src/scenes3.js`).
- 영역별 테스트 장면은 `src/scenes3<영역>.js`에 두고 `node shoot.cjs 3visual out ...`처럼 찍습니다.
- 대응 관계 (v3)
  - `src/arena3.js` + `src/env3.js` → `World/ArenaBuilder.cs`, `World/SkyDome.cs`, 조명과 포스트FX
  - `src/character3.js` → `Player/CharacterRig.cs`, `Player/PlayerVisual.cs` 포즈
  - `src/hud3.js` → `View/HUD.cs`, `View/WeaponWheel.cs`, `View/UIStyle.cs`
  - `src/menu3.js` → `View/MenuUI.cs`
- Unity 좌표(왼손, +Z 앞)로 만들고 한 번에 변환합니다 (`u.js`: z 반전, 쿼터니언 (-x,-y,z,w), Euler는 Ry·Rx·Rz). 조명 세기는 ×π입니다.
- 폰트는 `fonts/`(→ `Assets/Skylash/Resources/Fonts` 심볼릭 링크)의 Pretendard와 Oxanium을 씁니다.
