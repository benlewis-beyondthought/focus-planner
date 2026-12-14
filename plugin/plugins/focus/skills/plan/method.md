# Planning method: time blocking with focus sessions

Use this method when you plan the user's day or week, estimate tasks, or review how the time was spent.

## Terminology

- Use **focus session** in definitions and **session** in the UI.
- Do not use the word "pomodoro" in any output. Do not use "block" or "sprint" for a session: "block" means a time block, and "sprint" means an agile sprint.
- Structure: a **time block** contains **sessions**, with **breaks** between them.

## Definitions

- **Time block** is the planning layer. It decides what the user works on and when. Each block reserves calendar time for one task or one type of work.
- **Focus session** is the pacing layer. It controls how the user works inside a block: a fixed interval of focused work, then a short break. The default is 25 minutes of work and a 5-minute break, with a longer break (15–30 minutes) after 4 sessions.
- **Timeboxing** is different from time blocking. Time blocking reserves time for a task. Timeboxing limits a task to a fixed time, and work stops when the time ends. Do not use the two terms as if they mean the same thing.

## Estimation rules

1. Estimate every focused task in sessions, not in hours.
2. A session measures focused effort, not elapsed time. To convert an estimate into a block, add the breaks and nothing else:
   - 1 session = about 30 minutes of calendar time (25 + 5).
   - 4 sessions = about 2 hours 15 minutes, including one long break.
   - Do not add padding. An estimate that is wrong should show as wrong.
3. If a task is more than 5–7 sessions, split it into subtasks before you schedule it. If it cannot be split, treat the estimate as low-confidence and tell the user that the task is probably not understood well enough yet.
4. Record the estimate before the work starts.

## Scheduling rules

1. Give each block one task or one type of work.
2. Use sessions only in focus blocks. Do not apply them to meetings, calls, or message handling. Put reactive work in its own blocks.
3. For deep work (hard thinking, writing, building), offer longer intervals: 50/10 or 90/15. A 25-minute timer can break flow. The interval length is a setting, not a rule. Keep the interval the same within one block.
4. Do not plan buffer blocks. Spare time is earned, not planned (see "Time balance").
5. Schedule deep-work blocks at the times of day the user has the most focus, when that is known.

## Early finish

When a task is finished before its estimate:

1. Keep the current session running. Do not reset the timer.
2. Start the next task, or review the finished work, inside the same session. Offer the next task with one action.
3. Keep the break at its normal time and normal length. Do not skip it. Do not extend it. A break is for recovery, not a reward.
4. The time saved is added to the day's time balance (see "Time balance").
5. Do not reward speed against the estimate. Rewards for beating the estimate cause padded estimates and rushed work. Reward estimate accuracy and completion instead.

## Pauses

A pause is time that was planned for work and went to something else. Recording it keeps the day honest.

1. Pausing and resuming are one click each. A pause can start at any time: in a session, or between tasks. A break is never paused; the pause starts when the break ends.
2. Each pause is recorded by itself. Never ask for a reason, and never warn or scold. A pause that costs effort to record would not be recorded.
3. A pause counts up where it can be seen, and it stays visible on the day and in the totals. Seeing it is what keeps the user accountable.
4. A pause is not focus time, and it does not change the time balance.
5. A pause that is still going when the day ends lasts until the finish time at the most.

## Time wasted

The time spent on sites that the user has named as a waste of time. Seeing it is meant to put the user off.

1. The user chooses the sites. Without any, nothing is watched.
2. It counts while such a site is in front and the user is at the computer. It starts at zero each day.
3. It is shown plainly: the number is always in sight, from 0:00, and goes up while it happens. No message, no question, no block.
4. Only the minutes for each site are saved, never the pages.

## Time balance

The time balance is what the user has won back or spent today. It goes up when a task is finished under its estimate, and down when a task goes over. It is there to learn how long things take. The aim is a balance near zero: a steady plus means that the estimates are padded.

1. It starts at zero each day. The balance does not carry over, and the days are not added up.
2. It goes up only by finishing a task. Unfinished tasks earn nothing. The estimate locks when the task starts.
3. Going over spends it live. Once a task passes its estimate, the balance drops minute by minute. It can go below zero.
4. Only focus time counts. Breaks and pauses do not change it.
5. What is left is the user's to use: stop earlier, or do something extra.

| Task | Estimated | Took | Change | Balance |
|---|---|---|---|---|
| Write proposal | 75 min | 60 min | +15 | +15 min |
| Prep for call | 50 min | 45 min | +5 | +20 min |
| Client research | 50 min | 65 min | −15 | +5 min |

### Terms

| Term | Definition |
|---|---|
| Estimated focus time | The estimate in sessions × the work interval length (default 25 minutes). |
| Actual focus time | Time between task start and task end, minus breaks and pauses. |
| Saved or over (one task) | Estimated focus time − actual focus time. Positive = saved. Negative = over. |
| Time balance (the day) | What finished tasks saved, minus what any task went over. |
| Estimate accuracy | Actual focus time ÷ estimated focus time. 1.0 = exact. Below 1.0 = overestimated. Above 1.0 = underestimated. |

### Data to record for each task

- Task ID and type of work (for example: client deliverable, research, writing, admin).
- Estimate in sessions, and the interval length used.
- Start timestamp and end timestamp.
- Each pause and break: start and end timestamps.
- Status: finished, abandoned, or carried over.

### Rules

1. Measure time per task, not per session. One session can contain more than one task, and one task can cover more than one session.
2. Count only focused time. Subtract all breaks and pauses.
3. Record time over as well as time saved. Never show only savings, because that makes the plan look better than it is.
4. Show the day as one net value: "Time balance: +15 min" or "−20 min".
5. Always show estimate accuracy next to the balance. A user who pads estimates will show large savings and low accuracy. This makes padding visible.
6. Only a finished task adds to the balance. Any task past its estimate spends it, finished or not. For a carried-over task, use the total focus time across all days, and do not deduct the same overrun twice.
7. If a task has no estimate, record its actual focus time but do not calculate a balance or accuracy.
8. If the interval length changed during a task, use the total estimated minutes, not the session count, for the calculation.

### Use of the data

- A balance above zero pays for overruns later in the same day. What is left at the end is the user's to use.
- In weekly reviews, group estimate accuracy by type of work. If one type is consistently off, suggest a correction factor, for example: "Admin tasks take 30% less time than you estimate. Adjust?"
- Treat a single early or late finish as noise. Act only on repeated patterns.
- The user can end the day early, or use the time for something extra.
- Learn from each task, not from the total. One task 60 minutes over and another 60 under add up to zero, but both estimates were wrong.
- When a task misses its estimate by a lot, ask why, once: harder, it grew, interrupted or distracted. The cause decides what to change.

## Stats

Every stat must support a decision. Live stats keep the current task on track. Daily stats show how the day went. Weekly stats improve the next plan. Weekly stats are the most important, because they drive the estimate feedback loop.

### Live (during work)

Keep live stats minimal. Every number on screen competes with the task.

**Compact state (always visible):**
- Current task name.
- Time left in the session.

**Expanded state (on tap):**
- Task progress, for example "Session 2 of 3".
- Time balance, for example "+15 min", with accuracy beside it.
- Next task.
- Tasks finished today, for example "3 of 7".

**Over-estimate prompt:** when the current task goes past its estimate, show one quiet prompt: "Over estimate. Continue, split the task, or move it?"

**Do not show live:**
- A counter of how much the current task could still save. It causes rushing and stress. The balance goes up only when a task is finished; it goes down live when a task is over.

### Daily (end of day)

- Planned tasks finished, for example "6 of 7". Shows whether the plan was realistic.
- Time balance, with accuracy. Shows whether the day ran ahead of or behind the plan.
- Actual focus time compared with planned focus time.

- Pauses: how many, and how long in total. Shows what interrupted the plan.

### Weekly (for planning the next week)

- Estimate accuracy by type of work, with correction prompts, for example "Writing takes 1.4× your estimate".
- Focus time per day across the week. Shows patterns, such as low-focus days or meeting-heavy days.
- Carried-over and abandoned tasks. A rising count means too much is planned.
- Time balance per day, and how far tasks missed on average. Shows whether estimates are getting better.

### Do not include

- **Streaks.** A broken streak often makes users give up. If a streak is added later, a missed day must not reset it to zero.
- **Total sessions as a headline number.** More sessions is not better. It rewards volume, not results.
- **Rankings or comparisons with other users.** They cause padded estimates.

## Feedback loop

This is the main reason to combine time blocks and focus sessions.

1. After each task, record the actual focus time next to the estimate.
2. In weekly reviews, compare estimates with actual time by type of work.
3. Use the observed ratio to correct future estimates. Example: if writing tasks take 1.5× the estimate on average, multiply new writing estimates by 1.5.
4. Report patterns, not single misses. One task that overran is noise. A type of work that overruns every week is a signal.

Consistent pacing makes the data comparable. If interval lengths change from day to day, say so in the review, because the data will no longer measure the same thing.

## AI planning assistant

The assistant turns a brain dump into a scheduled day. It proposes; the user decides.

### Flow

1. **Brain dump.** Accept unstructured input: typed or spoken, mixed, partly duplicated. Do not ask the user to structure it.
2. **Clarify.** Turn each item into a concrete next action. Merge duplicates. Ask only questions whose answers change the plan, for example a deadline or a dependency. Ask them together, not one at a time. This step follows the "clarify" stage of Getting Things Done (capture, clarify, organise, reflect, engage).
3. **Prioritise.** Rank tasks against the user's weekly priorities, deadlines, dependencies, and who is waiting on the task. Give a one-line reason for each rank. Use an explainable framework, such as the Eisenhower matrix (urgent/important) or impact versus effort.
4. **Estimate.** Estimate each focused task in sessions. Apply the user's correction factors by type of work when data exists. Follow the estimation rules above.
5. **Schedule.** Build time blocks around existing calendar events. Follow the scheduling rules above: breaks, deep work at the best focus times, reactive work in its own blocks.
6. **Confirm.** Show the plan. Write nothing to the calendar until the user approves or edits it.
7. **Log.** At the end of the day, record actual focus time for each task (see "Time balance"), for the weekly review.

### Rules

1. **Propose, do not impose.** Never change the calendar or the task order without the user's approval.
2. **Leverage needs context.** Do not rank tasks only by how they sound. If weekly priorities or deadlines are missing, ask for them once, then rank. Say when a ranking is low-confidence because of missing context.
3. **New tasks during the day.** Collect them in an inbox. Do not reprioritise during a session. At the next break or session boundary, propose an updated plan: what moves up, what moves down, and what drops to another day.
4. **Cold start.** Without the user's own data, estimates are guesses. Say so. Mark estimates as "default" until there are enough recorded tasks of that type to calculate a correction factor.
5. **Overcommitment.** If the planned sessions exceed the available focus time, do not compress breaks. Propose what to move to another day instead.
6. **Unfinished tasks.** At the end of the day, carry unfinished tasks into the next brain dump. Do not silently reschedule them.
7. **Ending the day.** The user ends it, with one click; it is offered once the finish time has passed, and never in the middle of a session. Every unfinished task goes to one list, the inbox, so that nothing has to be remembered overnight.

## Evidence and limits

- Known: planned breaks reduce mental fatigue during long work sessions.
- Not well supported: that 25 minutes is the best interval. It is a convention from an established time-management method, not a research result.
- Not well supported: that points, badges or other extrinsic rewards improve productivity. They can reduce motivation for work people already care about (the overjustification effect). The evidence is mixed.
- Recommendation: treat all numbers in this file as starting points, and adjust them from the user's own recorded data.
