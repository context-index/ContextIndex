# Customer Portal architecture

Each feature lives in `src/features/<feature>` with its types, a data hook (`useInvoices`, `useSubscriptions`, ...) and its views.
Server state is owned by TanStack Query; there is no global client store. Errors from the APIs are RFC 7807 problem documents and
are shown with the design system's `ErrorState`.

## Authentication

The portal uses the company identity provider (OIDC, authorization code with PKCE). The session cookie is HTTP-only; the
browser never sees an access token.

## Accessibility

Every view is tested with keyboard only and a screen reader before release. Tables use real `<table>` markup with captions.
