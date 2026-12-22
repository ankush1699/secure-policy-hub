# Security controls

Only controls that exist today are listed. Tests are in `api/tests/SecurePolicyHub.SecurityTests` unless noted.

| Risk | Control | Code | Test that attacks it |
|---|---|---|---|
| Error messages reveal code or secrets (API8) | Generic Problem Details with a correlation ID | `Program.cs` | `MisconfigurationTests.An_unexpected_error_reveals_nothing_about_the_code` |
| Another website reads API responses (API8) | CORS allows exact origins from configuration | `Program.cs` | `MisconfigurationTests.Other_origins_get_no_cors_permission` |
| Framing, content sniffing, script injection (API8) | Security headers on every API response | `SecurityHeadersMiddleware.cs` | `MisconfigurationTests.Every_response_carries_security_headers` |
| Cross-site scripting in the web app | Content Security Policy with a new nonce per page load | `web/nginx.conf` | CI job "Clean clone starts with Docker Compose" checks that the header is sent and the nonce is filled in |
| Forged log entries | Correlation IDs accepted only in a strict format | `CorrelationIdMiddleware.cs` | `MisconfigurationTests.A_suspicious_correlation_id_is_replaced` |
| API documentation exposed in production (API9) | OpenAPI and Scalar are mapped in Development only | `Program.cs` | `MisconfigurationTests.Api_documentation_is_not_served_in_production` |
| Faked client address | `X-Forwarded-For` trusted only from the configured network | `Program.cs` | None yet |
| Container break-out | Unprivileged users, no Linux capabilities, read-only API file system | `docker-compose.yml`, Dockerfiles | None; checked by reading |
| Leaked secrets in the repository | `.env` is generated with random values and ignored by Git | `scripts/init-env.sh` | None; checked by reading |
| Compromised build step | GitHub Actions pinned to commit hashes, read-only token | `.github/workflows/ci.yml` | None; checked by reading |

## To enable when the repository is public

CodeQL and GitHub secret scanning are free for public repositories. On a private repository they need a paid plan, so they are not set up yet.
