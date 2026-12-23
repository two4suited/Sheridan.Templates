# Sheridan.Templates

`dotnet new` and `aspire new` templates for Aspire apps that provision Azure with Pulumi. See [README.md](README.md) for the templates and how to test them.

A merge to `main` reaches users at once. Brian's pull requests, including those from his Claude sessions, skip the GitHub Actions checks: before merging, run this on the commit to be merged, and say on the pull request that it passed. Don't merge before it does.

```shell
scripts/check.sh
```

Where the script can't run (cloud sessions that can't reach NuGet search), run it on Brian's Mac, or start the Tests workflow by hand on the branch (`gh workflow run test.yml --ref <branch>`) and wait for it to pass.

Pull requests from anyone else, Dependabot included, run the Tests workflow: don't merge those before it passes. A new workflow that runs on pull requests needs the same `if` on its jobs.

## Triaging issues

Use the `triage-issues` skill (`.claude/skills/triage-issues/SKILL.md`) to label and prioritise issues. This repository has no numbered releases, so issues get no version label.

## Pull requests

Branch off `main`. When a change affects the main README or a template's README, update it in the same pull request, and write `Closes #<n>` when it fixes an issue.

Follow the `review-and-merge` skill (`.claude/skills/review-and-merge/SKILL.md`) for every pull request: a separate Claude Opus subagent reviews it, the findings are fixed, and it is squash-merged and its branch deleted. Brian doesn't review pull requests, so don't ask for a review or leave a finished one open.

## Changing these skills

Both skills are copies. Change them in [Sheridan.Skills](https://github.com/two4suited/Sheridan.Skills/tree/main/skills) first, then copy the file here.
