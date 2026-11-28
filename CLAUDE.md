# CLAUDE.md — repository guide

This repository holds two unrelated projects:

| Path | What | Notes |
|---|---|---|
| `/` (root: `index.html`, `app.js`, `net.js`, `bot.js`, `config.js`, `style.css`, `supabase_setup.sql`) | **과학 연구 쟁탈전**, a static web board game (GitHub Pages + Supabase) | Leave it alone unless a task is explicitly about it. |
| `SkylashUnity/` | **SKYLASH**, a Unity 6 online PvP wire-action game | Nearly all current work. **Read `SkylashUnity/CLAUDE.md` first.** |

## House rules (whole repo)

- Talk to the user in **Korean**. In-game text is Korean too. Code, comments and commit messages are in English.
- Develop on the session's assigned branch only. Never push to `main`. Do not open a PR unless asked.
- Never put model names or IDs in commits, code or docs. Never commit secrets or the user's personal details.
- Be honest about verification limits: Unity cannot be run in the cloud container, so say so instead of claiming in-engine testing.
