# Delay: initiative relocation and original boundary preservation

Status: shared authorized transition planner for the December 3 approved ordinary Delay procedure. Initiative scheduler and persistence remain owned by the encounter host.

## Declaration

NativeDelayResolution requires declaration at the original turn boundary **before** applying the activity StartTurn resource refresh. The scheduler must offer the choice before refresh; declaring after refresh is rejected even if no ordinary action has been spent. This is a technical ordering requirement to implement the approved no-duplicate-refresh rule, not an extra player declaration phase. The authority verifies actual original participation, no prior ordinary activity, absence of an active interruption, current schedule and actual Combat Group membership.

Standard uses a later valid position; Block uses a distinct existing later position of the same Combat Group. The verified circular schedule supplies order and pending merge evidence, including cyclic and roster-driven merges. No allied-group substitution or independent block creation. Same-round later or next-round distinct positions can be represented; a cross-round move forfeits the original round's turn. The host persists the new position for future rounds. No grouping algorithm or automatic merge penalties are introduced.

## Boundaries

- Declare returns a relocation proposal and leaves activity state unchanged.
- OriginalStart and OriginalEnd require exact original logical boundary IDs and distinct verified effect processing receipts. Process applicable deadlines (including Ready) and mandatory recurring effects at their original boundary, without resource refresh. The scheduler determines simultaneous order and commits all due effect plans and receipts atomically. These operations do not themselves execute effects.
- DestinationStart requires both original boundary receipts, current destination verification and no prior destination start. It applies the existing activity StartTurn transition once, with the destination turn ID.
- DestinationEnd applies the existing EndTurn transition once. The independent policy refreshes at destination start; shared-end-turn refreshes at destination end. No extra refresh at declaration or the original boundaries. Effects newly created at the destination use its boundaries, and existing recurring effects must not replay their original processed occurrence. Subsequent occurrences follow the persisted new schedule; the host verifies exact recurrence identity, not a blanket suppression of all destination effects.
- Reactions while waiting still use the existing off-turn budget. No ordinary turn resources or interrupt permission are granted by postponement.

## Integration boundaries

The owning scheduler stages these plans with initiative membership, actual original/destination boundary processing, current resource state, effects and event receipts. It must suppress direct ordinary start/end commands for the relinquished turn, prevent another ordinary turn in the same round, and enforce exactly-once occurrence processing across all paths. This planner records a single pending relocation and its settlement, and rejects duplicate transitions; it does not provide an encounter-wide participation ledger or authorize repeated postponement. Changed destinations after valid declaration require explicit scheduler adjudication; no fallback position, refund, or extra turn is invented. Automatic restructuring remains separate. No public endpoint or new persistent store.

Tests cover both budget policies, Standard/Block, same/cross-round relocation, original boundary no-refresh, distinct receipts, duplicate transitions, group and pending merge constraints, authorization, and pre-refresh declaration.
