# Contract: API Errors

Every answer from the API with status 400 or higher uses this format, including unknown addresses and unexpected failures. Only requests that the web server refuses before the API reads them, because they are malformed or their address or headers are too long, have an empty body. The content type is `application/problem+json`.

```json
{
  "status": 400,
  "code": "validation_failed",
  "traceId": "4bf92f3577b34da6a3ce929d0e0e4736",
  "errors": { "displayName": ["too_short"] }
}
```

An answer with status 429 can also have `retryAfter`, the whole number of seconds until the next try:

```json
{
  "status": 429,
  "code": "too_many_requests",
  "traceId": "4bf92f3577b34da6a3ce929d0e0e4736",
  "retryAfter": 900
}
```

## Codes

| Code | Status | Meaning |
|---|---|---|
| `bad_request` | 400 | The request cannot be read |
| `validation_failed` | 400 | One or more fields are invalid; `errors` is present |
| `not_found` | 404 | The address or item does not exist |
| `method_not_allowed` | 405 | The address does not support this method |
| `unsupported_media_type` | 415 | The body has the wrong content type |
| `internal_error` | 500 | Unexpected failure |

Later features add their own codes. Another status without its own code uses `request_failed` below 500 and `internal_error` from 500.

## Rules

- Codes are lower case with underscores. Once released, a code is never renamed or given a new meaning.
- There is no exception text or stack trace, in any environment.
- An answer has only the fields shown above. The standard `type`, `title`, `detail` and `instance` are removed.
- Field names match the JSON request, also when a property has another name there. A field inside another is written `parent.child`, and one in a list `items[0].child`.
- Field codes come from the FluentValidation validator of the request (since 004, [0007](../../../docs/decisions/0007-api-structure.md)): each rule names its code, such as `MinimumLength(3).WithErrorCode("too_short")`. An endpoint adds codes for what only it can find, such as a name that is `taken`. A rule without a code sends `invalid`, never the name or text of the library.
- A value of the wrong JSON type cannot be read, so it is `bad_request`, not `validation_failed`.
- `retryAfter` is present only with status 429. It is at least 1 and has the same value as the `Retry-After` header.
- `method_not_allowed` keeps the `Allow` header, as HTTP requires.
- The web app has a translated message for every code, and a general one for codes it does not know. The trace ID may be shown as a reference.

## In the API client

The client turns every failure into one error type:

| Situation | Result |
|---|---|
| Answer in this format | The same `status`, `code`, `traceId`, `errors` and `retryAfter` |
| No answer or time limit reached | `code: "service_unavailable"`, no `status` or `traceId` |
| Answer in another format | `code: "unexpected_response"`, with the HTTP status |

The last two codes belong to the client. The API never sends them.
