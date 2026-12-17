---
description: Pin this session so `c restore` reopens it after a reboot ("2" puts it in window 2, "all" pins every open session, "sticky" keeps it pinned)
argument-hint: "[window number | all] [sticky]"
allowed-tools: Bash(@CLAUDE_SESSIONS@ pin:*)
---
!`@CLAUDE_SESSIONS@ pin ${CLAUDE_SESSION_ID} $ARGUMENTS`

Reply with only what that command printed, as-is. Don't do anything else.
