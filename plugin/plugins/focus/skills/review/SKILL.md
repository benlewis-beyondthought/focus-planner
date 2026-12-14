---
name: review
description: Review how the user's day or week went in their Focus app, find out where and why their time estimates miss, and improve the next plan. Use when the user asks for a daily or weekly review, how their time was spent, their time balance, how accurate their estimates are, why they keep overrunning, or where they struggle with time blocking.
---

# Review with Focus

The point of a review is a better next plan. Every number you show must support a decision.

Say **session**, never any branded name for it. The full method is in [../plan/method.md](../plan/method.md).

## The day

Call `get_plan` for that day. In two or three lines: tasks finished out of planned, the time balance with accuracy ("Time balance: +15 min, accuracy 0.80"), and focus time done against planned. If there were pauses, add the total ("paused 25 min"), without comment. Do the same for `wasted_minutes`. If a task has `missed_by_a_lot`, ask why in the same message, once, and record the answer with `update_task` and `reason`. Then list what is unfinished and ask what to do with each: plan it again, or drop it. Change nothing until they answer.

## The week

Call `get_review` (with `week_of` for an earlier week). The user sees the same numbers on the Stats page. Cover, in this order, only what is worth saying:

1. **Estimate accuracy by type of work.** Accuracy is actual ÷ estimated: 1.2 means it took 20% longer. Never show a balance without its accuracy.
2. **Patterns.** Only what `patterns` lists: those repeated for three weeks or more. A single miss is noise; do not comment on it. For each uncorrected pattern, offer the correction in words: "Writing takes 1.5× your estimate. Adjust new estimates?" On a yes, call `set_estimate_correction`.
3. **Focus time per day.** Name a day that stands out, and check the calendar for why (meetings, travel).
4. **Carried over and abandoned.** If it is rising, too much is planned.
5. **Time balance per day** (`balance_minutes`) **and `average_miss_minutes`.** The aim is a balance near zero, not a big plus. Whether the average miss shrinks from week to week is the best sign of learning. Never add the days up: each day starts fresh. A plus on most days means the estimates are too long; suggest shorter ones.
6. **Pauses** (`paused_minutes`), against the week before. State it plainly and never ask for reasons. Look for a pattern only if it is asked for: `get_plan` for a day lists when its pauses were.
7. **Time wasted** (`wasted_minutes`), by site, against the week before. The user wants to see it, so never leave it out or soften it. Do not lecture.
8. **Why tasks missed** (`reasons`). Name the one reason that comes up most, if there is one.

If `caution` is there, say it: the numbers do not compare like for like.

End with one to three changes for next week. Offer to plan it with the plan skill.

## Finding out why

When the user asks why they overrun, where they struggle, or what they can learn, call `get_history`. Look at four weeks first; go further back when there is too little.

1. Start with the groups that Focus worked out: by type, size of estimate, time of day and pauses. Look for one group that is clearly worse than the rest and has at least five tasks in it.
2. Check it against the reasons. The cause decides the fix:
   - **grew:** decide what done means before starting, or split the task.
   - **harder:** a longer estimate, or a short first task to find out what it takes.
   - **interrupted:** another time of day, or a block for messages before it. The calendar and email may show what interrupts.
   - **distracted:** a shorter interval, or an easier time of day.
   - **padded:** shorter estimates.
   - **easier** or **smaller:** nothing to fix, unless it keeps happening.
3. Look at `changes` and at planned against real start times: tasks that keep moving, or always start late, are often avoided or unclear.
4. Say what you found in one or two sentences with the numbers behind it, then suggest **one** change to try next week. Say how you will both know if it worked, and check it in the next review.

Say how sure you are. If `caution` is there, or a group is small, say that it is too early. A difference is not a cause: "tasks after 15:00 run over more" does not prove that the hour is why. Use other tools only to read, and only what the question needs.

## Never

- Do not guess a reason, or record one that the user did not give.

- No streaks, no total number of sessions, no ranking or score, no praise for beating an estimate. They cause padded estimates. Praise accuracy and finished work.
- Do not draw conclusions from little data. With fewer than three finished tasks of a type, say it is too early.
