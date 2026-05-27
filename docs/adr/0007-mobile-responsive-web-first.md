# v1 is responsive web only, mobile-first design; native app is a named post-launch candidate

Building a native app alongside the web platform doubles the build and maintenance surface for a solo developer. v1 ships as a responsive web application designed mobile-first. A native app (likely React Native, sharing logic with the Next.js frontend) is explicitly on the post-launch roadmap — not ruled out, deferred until mobile usage data justifies the investment.

## Consequences

- All UI decisions must be validated on mobile viewport from the start — not retrofitted later.
- React Native is the preferred native app path when the time comes, as it shares component logic with the Next.js frontend.
