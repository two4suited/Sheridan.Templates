# Sheridan.Templates

`dotnet new` and `aspire new` templates for Aspire apps that provision Azure with Pulumi. See [README.md](README.md) for the templates and how to test them.

A merge to `main` reaches users at once. The Tests workflow runs the tests on every pull request; don't merge before it passes. To run them locally:

```shell
dotnet test --project tests/Aspire.Templates.Tests
```

## Triaging issues

Use the `triage-issues` skill (`.claude/skills/triage-issues/SKILL.md`) to label and prioritise issues. This repository has no numbered releases, so issues get no version label.

## Pull requests

Branch off `main`. When a change affects the main README or a template's README, update it in the same pull request, and write `Closes #<n>` when it fixes an issue.

Follow the `review-and-merge` skill (`.claude/skills/review-and-merge/SKILL.md`) for every pull request: a separate Claude Opus subagent reviews it, the findings are fixed, and it is squash-merged and its branch deleted. Brian doesn't review pull requests, so don't ask for a review or leave a finished one open.

## Changing these skills

Both skills are copies. Change them in [Sheridan.Skills](https://github.com/two4suited/Sheridan.Skills/tree/main/skills) first, then copy the file here.
