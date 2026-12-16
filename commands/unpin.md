---
description: Unpin this session so `c restore` no longer reopens it
allowed-tools: Bash(@CLAUDE_SESSIONS@ unpin:*)
---
!`@CLAUDE_SESSIONS@ unpin ${CLAUDE_SESSION_ID}`

Reply with only the line that command printed, as-is. Don't do anything else.
