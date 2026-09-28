## Code Quality / Pre-Commit

Before committing, ensure extracted/refactored files preserve original directives (e.g., eslint-disable comments) and run the linter and full test suite locally.

## Debugging

When fixing a bug, confirm the root cause with logs or evidence before applying a fix; avoid speculative changes that can worsen the problem.

## Refactoring Conventions

For refactors, prefer the user's stated structural intent (e.g., state-specific subtype hierarchies, value types instead of enums) and ask before choosing an alternative pattern.

## Documentation

When updating documentation or restructuring docs, keep the root README and any cross-referenced docs in sync.
