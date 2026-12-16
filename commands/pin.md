---
description: Pin this session so `c restore` reopens it after a reboot (add "sticky" to keep it pinned)
argument-hint: "[sticky]"
allowed-tools: Bash(@CLAUDE_SESSIONS@ pin:*)
---
!`@CLAUDE_SESSIONS@ pin ${CLAUDE_SESSION_ID} $ARGUMENTS`

Reply with only the line that command printed, as-is. Don't do anything else.
