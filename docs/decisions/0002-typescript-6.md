# 0002: TypeScript 6 instead of 7

**Date**: 2026-12-24 | **Status**: Accepted, look again when `typescript-eslint` supports TypeScript 7

## Context

TypeScript 7 is a new, faster compiler. Version 7.1.2 was the newest release when this was decided. TypeScript 7 also replaced the programming interface that other tools use to read types, so each of those tools has to be changed first.

Our checks of `.svelte` files need two such tools: ESLint with `typescript-eslint`, and `svelte-check`.

## Decision

- The project uses TypeScript 6.0.3.
- `tsc` and `svelte-check` check the types.
- The type check inside `vp check` stays off (`typeAware` and `typeCheck` in `vite.config.ts`).

## Reasons

- `typescript-eslint` 8.77.0 [accepts TypeScript from 4.8.4 to below 6.1.0](https://typescript-eslint.io/users/dependency-versions/). Without it, ESLint cannot check TypeScript inside Svelte files. Oxlint does not replace it, because it finds no Svelte mistakes.
- `svelte-check` 4.8.2 supports TypeScript 7.1, but its [readme](https://unpkg.com/svelte-check@4.8.2/README.md) calls this experimental and says that results can differ.
- The type check of Vite+ uses [tsrs](https://viteplus.dev/guide/check), a copy of the TypeScript 7 checker [written in Rust](https://github.com/oxc-project/tsrs). With it, two different compilers would check the same code and could disagree.
- The project is small, so the speed of TypeScript 7 would save little time.

## Consequences

- Type checks are slower than they could be.
- We cannot use what is new in TypeScript 7.
- `typescript` stays below 6.1 in `pnpm-workspace.yaml`. An update tool must not raise it alone.

## When to look again

The makers of `typescript-eslint` follow their work on TypeScript 7.1 in [issue 13457](https://github.com/typescript-eslint/typescript-eslint/issues/13457), opened on 2026-12-24. When a stable release accepts TypeScript 7, try the update together with `svelte-check` and run all checks.
