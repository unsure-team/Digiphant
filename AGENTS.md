# AGENTS.md

## Dev Environment & Git Workflow

- This is a three-person Unity project. Check `git status` and the current branch before making changes.
- Read `ProjectSettings/ProjectVersion.txt` to identify the Unity version. Follow the existing project structure and conventions.
- `main` is the protected, stable branch. `dev` is the shared development and integration branch.
- Create a `feature/<name>` or `fix/<name>` branch from the latest `dev` for each new task.
- Never develop directly on `main` or `dev`.
- Codex may autonomously commit, push, and merge completed features into `dev` after passing available tests.
- Prefer merging into `dev` through Pull Requests rather than direct pushes.
- Never push or merge into `main` without explicit approval from the project owner after manual Unity testing.
- Never force-push, discard uncommitted changes, rewrite shared history, or overwrite teammates' work.
- Preserve Unity `.meta` files and GUIDs. Do not commit generated folders such as `Library/`, `Temp/`, or `Logs/`.
- Avoid unnecessary edits to shared Scenes or Prefabs. Never blindly resolve Unity YAML conflicts.
- Follow the existing Unity architecture, coding conventions, Input System, and package configuration. Do not upgrade Unity or major packages without approval.

## Testing Instructions

- Test every feature before marking it complete. Writing code alone is not sufficient.
- Run Unity compilation checks and relevant Edit Mode / Play Mode tests when the Unity Editor is available.
- Verify actual runtime interactions, including UI, input, animation, audio, physics, and scene transitions when relevant.
- Add or update automated tests for testable logic whenever practical.
- Fix errors and rerun relevant tests until they pass. Check for regressions.
- Verify that changes do not break existing functionality or introduce missing references.
- Do not use placeholder implementations, empty callbacks, or simulated success states to claim a feature is complete.
- If Unity cannot run, report unverified functionality and provide clear manual testing steps. Never claim unperformed tests passed.
- Before releasing to `main`, the project owner must test the integrated project in Unity, not just individual features.

## PR Instructions

- Use concise commit messages such as `feat: add player movement` or `fix: resolve audio issue`.
- Review the diff and run available checks before committing.
- Commit only relevant files and their required `.meta` files.
- Push completed work to the feature branch and open a PR targeting `dev`.
- Codex may merge a PR into `dev` after relevant checks pass and no unresolved conflicts remain. If Unity runtime testing is unavailable, explicitly mark the feature as unverified.
- Never automatically merge `dev` into `main`. Only the project owner may authorize this after manual acceptance.
- Include a summary, affected Scenes/Prefabs, test results, and known issues in each PR.
- Report the current branch, commit/PR status, verification results, and remaining work after each task.
- Never fabricate test results, commits, pushes, PRs, or merges.

## Branch Cleanup

- Keep `main` and `dev` as permanent branches.
- Delete `feature/*` and `fix/*` branches after they are successfully merged into `dev` and no longer needed.
- Codex may automatically clean up its own merged feature and fix branches without additional approval.
- Clean up both local and remote merged branches when safe.
- Verify that all intended changes are preserved before deleting a branch.
- Never delete branches containing unmerged work.
- Never automatically delete `main`, `dev`, or branches owned by other contributors.
- If a merged feature requires additional fixes, create a new `fix/*` branch from the latest `dev` instead of restoring the old feature branch.

## Human Acceptance

- The project owner primarily reviews functionality rather than code. Codex must perform available code checks and automated tests independently.
- For features requiring manual verification, provide the exact Unity Scene, setup steps, actions, expected results, and edge cases.
- The project owner tests the latest `dev` branch in Unity before approving promotion to `main`.
- Record the exact commit tested by the project owner. If `dev` changes afterward, the new changes must be validated before release.
- Fix issues found during acceptance testing on a dedicated `fix/*` branch and merge fixes back into `dev` before retesting.
- Never interpret silence, previous approval, or a successful automated test as permission to modify `main`.
