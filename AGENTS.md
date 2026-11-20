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

## Task Coordination & Progress

- Use GitHub Issues as the shared task record for new features and bug fixes. Keep ownership and current progress there; keep durable collaboration rules in this file.
- Before implementation, fetch current remote refs and perform a lightweight, task-scoped coordination check. Start with relevant Issue/PR titles, owners, statuses, short summaries, and feature/fix branch names. Consult closed Issues or merged PRs only when relevant to the task.
- Read detailed descriptions, changed-file lists, diffs, or code only when the initial check indicates overlap, a dependency, or unclear scope. Limit reads to the affected paths or symbols; do not routinely scan the entire repository, all history, or unrelated PR diffs. Code reads needed for implementation should also stay task-scoped.
- Reuse an existing Issue when it covers the task. Before coding, create or update the shared Issue with one accountable teammate as Assignee, the agreed scope, acceptance criteria, affected files/Scenes/Prefabs, and the working branch. Use the teammate's confirmed GitHub identity; do not guess ownership or reassign another person's task.
- After recording ownership, recheck that Issue's current Assignee and scope before starting. If another contributor owns the same feature, or scopes overlap, explain the overlap and coordinate a handoff or a clear split before changing the affected area. Work on independent, unclaimed scope may continue.
- Multiple Codex chats using the same GitHub account must coordinate through the recorded task branch. A matching Assignee alone does not establish that this chat owns active work.
- Coordinate edits to the same Unity Scene or Prefab explicitly, even when the features are different. Record who is editing that asset and arrange a handoff or separate assets before proceeding.
- Link the Issue in the feature/fix PR. Push meaningful work-in-progress commits to the task branch and open a draft PR when there is reviewable work, so teammates can see progress before the feature is finished. Keep unfinished work out of `dev` until the existing merge requirements are met.
- Update the Issue at meaningful milestones, when blocked, and when handing off or stopping work. Record what is done, what remains, blockers, verification results, and branch/PR links. Distinguish implementation, automated verification, manual acceptance, and merge status; do not invent completion percentages from commit counts.
- Keep a compact coordination note with the checked refs, relevant Issue/PR links, ownership, and scope; reuse it within the task. Refresh lightweight metadata after a break, scope change, or evidence of new remote work, then inspect only relevant changes since the last check. Do not repeat unchanged broad reads. Reuse teammates' completed functionality instead of implementing it again.
- After merging, update the Issue with the merged commit and any remaining manual acceptance. Close it only when its acceptance criteria are met; keep unverified requirements visible rather than treating a merge as proof of completion.
- If GitHub access or fetching fails, report which coordination information is unavailable. Do not claim that no one else is working on a task; obtain ownership confirmation before starting work whose scope cannot be checked.
- Each teammate must pull the current `dev` guidance and ensure their Codex can access the repository's Issues and PRs. `AGENTS.md` does not synchronize separate Codex chats, expose teammates' unpushed local work, or create background monitoring. Periodic reports or notifications require a separately configured mechanism.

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
