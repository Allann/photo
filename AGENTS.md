Add under a ## Code Quality / Pre-Commit section\n\nBefore committing, ensure extracted/refactored files preserve original directives (e.g., eslint-disable comments) and run the linter and full test suite locally.
Add under a ## Debugging section\n\nWhen fixing a bug, confirm the root cause with logs or evidence before applying a fix; avoid speculative changes that can worsen the problem.
Add under a ## Refactoring Conventions section\n\nFor refactors, prefer the user's stated structural intent (e.g., state-specific subtype hierarchies, value types instead of enums) and ask before choosing an alternative pattern.
Add under a ## Documentation section\n\nWhen updating documentation or restructuring docs, keep the root README and any cross-referenced docs in sync.
