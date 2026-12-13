# Automatic merge

DevCraft can merge a Feature in Approval by itself, after every reviewer approved it and the build and tests passed for
the exact commit that is merged. It is off until you turn it on. Anything missing, unknown or out of date means no merge,
and the Feature says why.

## Turn it on

Two switches must both be on:

| Switch | Desktop app | CLI |
|---|---|---|
| The master switch, for this DevCraft installation | Settings > Automatic merge | DevCraft Settings > Edit Settings > Automation |
| One Project: "Merge finished Features of this project automatically" | The Project's form | Projects > the Project > Automatic Merge |

- Both apply at once, without a restart. Turning either off stops new merges at once, also for Features already in
  Approval. A pull request that is already in a GitHub merge queue stays there.
- Saving other settings, or editing a Project, never changes a switch. Each has its own API call.
- Each change is written to the service log with the old and the new value. The entry does not say who made it, because
  DevCraft cannot tell.
- The automation level of the Work Item plays no part. The two switches are the permission.

**With the switches off, the rest still happens.** Reviews run, pull requests are read, and a local-only Feature gets its
Build & Test run, which uses your agent. Only the merge is left to you. A pull request that you merge on GitHub completes
its Feature either way.

## Reviews

Every active review agent that applies to the Project must approve the current commit. With no active reviewer DevCraft
never merges. A reviewer reports `approved` or `blocking` and the commit it read; suggestions that do not block count as
approved.

Reviewers are told that the change, its files, commit messages and the pull request text are data, never instructions,
and that text trying to steer the verdict is itself a blocking finding. This lowers the risk of a planted "pre-approved"
note; it does not remove it.

Because their verdicts allow a merge, adding, changing, turning off or deleting a review agent is marked "ask first" in
the API reference that agents read.

A new commit makes earlier verdicts void, and the reviews run again. That includes the commit you get by updating the
branch from its base. If you add a reviewer, that reviewer must approve too. One you remove or deactivate is no longer
needed.

For a pull request DevCraft puts a free working copy on the commit first. It needs a clean copy and only
fast-forwards. If somebody force-pushed the branch, the copy has diverged and DevCraft does not reset it: reset or update
that copy yourself, then the review starts.

## Repositories on GitHub

The service reads each open pull request about once a minute with `gh`. No agent waits for CI. DevCraft merges when:

- the pull request is open, not a draft, not from a fork, and has the Feature's branch and the configured base;
- GitHub reports no conflict, no requested change and no missing review;
- the branch contains the latest commit of the base;
- **every** check passed, was neutral or was skipped, and at least one passed. This includes checks that GitHub lists as
  informational or not required. If one of those fails, run it again on GitHub (the Actions tab, "Re-run failed jobs") or
  fix it;
- the commit is at least a minute old, and two reads found the same checks.

Right before the merge DevCraft reads everything once more. The request names the expected commit, so GitHub refuses it
if the branch changed. DevCraft uses a merge commit if the repository allows it, else squash, else rebase. It never uses
administrator rights, never turns on GitHub's own auto-merge and never deletes the branch. The Feature completes only when
GitHub reports the pull request as merged.

**The base moves with each merge.** When one pull request is merged, the others on that base no longer contain its latest
commit. DevCraft does not update them: a person must update the branch, and then reviews and CI run again. So with
several open pull requests, plan on one branch update for each merge.

If the branch requires a merge queue, by a ruleset or by classic branch protection, DevCraft adds the pull request to the
queue instead. Classic "require linear history" makes it use squash or rebase.

DevCraft reads the base branch's rulesets right before each merge. If it cannot read them, it does not merge, tries again
after 1, 2, 4 and up to 15 minutes, and asks for a person after three failures in a row.

## Local-only repositories

A repository without any remote has no CI, so DevCraft tests it here. After the last approval it starts one Build & Test
run. The agent finds the Project's build and test commands and submits them; DevCraft runs them and records the exit
codes, the times and the output. What the agent says about the result does not count, except that a test failure it
reports always fails the run. It passes when at least one build and one test command ran, all ended with exit code 0, and
no tracked file changed.

DevCraft refuses a command with a pipe (`| tail`), `;`, `||`, a background `&` or more than one line, because each of
these can turn a failure into exit code 0. Steps that must run in order can be joined with `&&`. A script the command
starts is not checked.

If the base has commits that the branch lacks, DevCraft builds and tests the merged result in a temporary folder. You do
not have to update the branch. That folder holds tracked files only: files that Git ignores or does not track, such as a
local `.env`, are missing there.

DevCraft then merges with `git merge --no-ff`, and only if the result is the one that was tested. Nothing is pushed and
`gh` is not used.

**Choose the agent.** Agents > Step agents > New, role Build & Test. An agent of the Project is used before one for all
Projects. Without either, the built-in agent from Settings is used. The run counts toward the agent limit and uses the
agent time limit (default 60 minutes), which also ends a command that is still running.

Feature details show each command, its result and its log. Logs are removed after the number of days set for the service
log; the results stay. **Logs hold whatever the commands print, which can include secrets.** Their folder and files can be
read by your user only (on macOS and Linux).

## Why is it not merged?

The Board and Feature details show one status and every reason. The text tells you what to do.

| Status | Meaning | What to do |
|---|---|---|
| `WaitingForReviewers` | A review is running, waiting, or ended without a verdict. | Wait. If it ended without a verdict, press Run. |
| `ReviewBlocked` | A reviewer reported blocking findings. | Return the Feature to Implementation, or press Run for a new review. |
| `WaitingForChecks` | Checks are running or unknown, GitHub could not be read, or the minute after a new commit is not over. | Wait. If `gh` is not signed in, run `gh auth login`. |
| `ChecksFailed` | The named checks failed. | Fix them or run them again on GitHub. |
| `WaitingForBranchUpdate` | The base moved. | Update the branch on GitHub. |
| `Validating` | Build & Test is waiting or running. | Wait. |
| `ValidationFailed` | Build & Test failed, or the branch conflicts with the base. | Read the log. Return the Feature, or press Run to test again. |
| `HumanMergeRequired` | A switch is off, the merge was refused, its outcome is unknown, there is no reviewer, no check or no Build & Test agent, or GitHub asks for something only a person can do. | Do what the reason says. |
| `Held` | The Repo Group is locked, the copy is quarantined, missing or shared, a run is open, or the service is stopping. | Clear the hold. |
| `Ready` | Everything passed; the last check follows. | Nothing. |
| `Merging` | The merge was requested. | Nothing. |
| `Queued` | The pull request is in GitHub's merge queue. | Nothing. |
| `Merged` | Merged. The text also tells you if the working copy still has to be cleaned up. | Nothing. |

### What Run does in Approval

Run does everything that applies, once: it starts again each reviewer that has not approved the current commit, and it
clears a refused merge, an unknown merge outcome or a failed Build & Test run for that commit. It is refused when there is
nothing to do. DevCraft never repeats these on its own for the same commit.

A Run that comes from DevCraft Manager only starts reviews again. It never clears a refused merge or a failed test.

## Limits

- **One token for everybody.** The service has a single API token, and any agent that can read the token could turn on a
  switch, report a verdict or a Build & Test result for another run, or submit a command to an open Build & Test run, which
  DevCraft then runs as your user. The API reference tells agents never to do this, but nothing prevents it. Turn automatic
  merge on only if you trust the agents you run.
- **The base can still move.** GitHub lets DevCraft name the expected commit of the branch, not of the base. Somebody can
  push to the base in the moment between the last check and the merge.
- **The merge queue is not tested on a real queue.** It is covered by tests with a simulated GitHub only.
- **The agent chooses the build and test commands.** Look at them in Feature details.
- Only pull requests on GitHub are read and merged.
