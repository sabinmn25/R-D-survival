# WebPreview — 디자인 확인용 미리보기 렌더러

Unity 없이 맵, 캐릭터, HUD의 모습을 브라우저(Three.js)로 확인하는 도구입니다. `ArenaBuilder`, `CharacterRig`, `HUD` 같은 C# 생성 코드를 같은 시드(.NET `System.Random`을 그대로 이식)와 같은 수치로 옮겼습니다. Unity 코드를 고치면 이쪽도 맞춰서 고쳐야 합니다.

```bash
npm install                      # three.js
python3 -m http.server 8765      # 이 폴더에서
node shoot.cjs 2 out menu swing combat lineup aerial roof street   # Playwright 필요
```

- `v=1`: 처음 버전, `v=2`: 현재 디자인
- `src/arena2.js`는 `ArenaBuilder.cs`, `src/character2.js`는 `CharacterRig.cs`, `src/hud2.js`는 `HUD.cs`와 `MenuUI.cs`를 옮긴 것입니다.
