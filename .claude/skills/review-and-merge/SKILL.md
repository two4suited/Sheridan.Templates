---
name: review-and-merge
description: The standing rule for every pull request. Claude Opus reviews it, the findings are fixed, and it is merged without waiting for the user. Use whenever a pull request has been opened or is ready, whatever the work was (issue, chore, docs, dependency update), and when asked to review, merge, finish or land a PR.
---

# Review and merge a pull request

The user does not review pull requests. Opus reviews them, and then they get merged. Do the whole workflow without asking: don't request the user's review, don't hand over a PR as "ready for you to review", and don't leave a finished PR open.

Where the repo sets its own review or merge steps (reviewer agent, which model fixes findings, comment layout, merge method, whether to wait for checks), follow those for that step. Look in `AGENTS.md`, `CLAUDE.md`, `CONTRIBUTING.md` and `.claude/skills/`. If the merge method isn't written down, use the one recent merges on `main` used.

## 1. Opus review (read-only)

Use the repo's `reviewer` agent (`.claude/agents/reviewer.md`) if it has one and it runs on Opus. Otherwise start a subagent: `Agent` with `model: "opus"`, told to be **read-only** (no edits, commits, pushes or GitHub comments).

Give it the PR number, the checkout path, a short summary and the issue text if there is one. Ask it to check correctness, security, missing tests, README/docs gaps and repo conventions, to verify each finding, and to rank findings by severity.

Always use a separate reviewer, even when your own session runs on Opus: reading your own diff is not the review.

## 2. Fix and repeat

1. Fix every real finding and push to the PR branch. If you judge a finding wrong or out of scope, say why, and file an issue (`create-issue`) for anything real that can wait.
2. Re-run the affected build and tests.
3. If the fixes changed anything significant, start a fresh Opus review of the updated diff.
4. Repeat until no important findings remain. Cap at 5 rounds. If it is still not clean, stop and report what remains instead of merging.

Post the result on the PR before merging: each finding with its solution, or why it was not changed. If there were none, say so.

## 3. Merge

Unless the repo says otherwise, wait for running checks, then squash-merge. `<sha>` is the head that was reviewed, or the head after minor fixes you checked yourself:

```bash
gh pr ready <n>          # drafts only
gh pr merge <n> --squash --delete-branch --match-head-commit <sha>
```

Where `gh pr` commands are refused (some cloud sessions allow only REST), use:

```bash
gh api repos/{owner}/{repo}/commits/<sha>/check-runs                       # checks
gh api repos/{owner}/{repo}/issues/<n>/comments -f body='<review result>'  # post the result
gh api -X POST repos/{owner}/{repo}/pulls/<n>/ccr/ready_for_review         # drafts only; Claude Code cloud sessions
gh api -X PUT repos/{owner}/{repo}/pulls/<n>/merge -f merge_method=squash -f sha=<sha>
```

Never merge with a failed check or a conflict, and never bypass branch protection. Fix the cause instead.

## 4. Report

Afterward, tell the user what merged, with the PR link, and any notable findings.

## When to stop and ask

- The user said to leave this PR open or wants to look at it first.
- The review is still not clean after 5 rounds, or a finding needs a decision only the user can make.
- The PR comes from an outside contributor, not the user, their sessions or their bots (Dependabot, Renovate, GitHub Actions).

Package releases don't wait for the user either; follow the `release` skill. A production deploy still needs the user's request, and so does a release tag that starts one (updating a documentation site doesn't count).
