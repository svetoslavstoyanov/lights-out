# Safety Checklist: Technical Cleanup

**Purpose**: Check that the requirements protect against silent changes and lost protections
**Created**: 2027-01-01
**Feature**: [spec.md](../spec.md)
**Depth**: short. **Assessed by**: Claude, at the human's request. The human reviews.

## Behaviour that stays the same

- [x] CHK001 Is "the same behaviour" spelled out, including headers and cookies? [Clarity, Spec §FR-007]
- [x] CHK002 Are the order of checks and the counting towards limits covered? [Gap, Spec §FR-007]
- [x] CHK003 Are answer times that hide whether an account exists covered? [Gap, Spec §FR-007]
- [x] CHK004 Are emails and log contents covered? [Completeness, Spec §FR-007, SC-002]
- [x] CHK005 Does the spec say what happens to behaviour that no test covers today? [Gap, Spec §FR-014]
- [x] CHK006 Is the one allowed difference in the published description consistent across the spec? [Consistency, Spec §US2-AS2, FR-007]
- [x] CHK007 Can "actions happen completely or not at all" be checked for actions across features? [Measurability, Spec §FR-007]

## Removing tests safely

- [x] CHK008 Is the list of protections that keep a test complete, including other websites, headers, cookies, passwords and email links? [Completeness, Spec §FR-010]
- [x] CHK009 Is "one test" clear for a protection that guards several actions? [Ambiguity, Spec §FR-010]
- [x] CHK010 Must the covering test be named before a security test is removed, also in story 1? [Gap, Spec §FR-015]
- [x] CHK011 Do the rules of feature 001, such as no secrets in the repository, count too? [Coverage, Spec §SC-004]
- [x] CHK012 Is it defined which of two tests of the same rule stays? [Clarity, Spec §FR-008, FR-009]
- [x] CHK013 Is it defined what is recorded for a removed case? [Completeness, Spec §FR-011]

## Notes

- `[x]` means the requirement is well written, not that it is built.
- Changed the spec to pass: CHK001 to CHK005, CHK008 to CHK011. The others passed as written.
