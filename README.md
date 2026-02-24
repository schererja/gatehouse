# Gatehouse

A self-hosted, lightweight feature flag control plane designed for small engineering teams and internal platforms that need deterministic feature flag management without the complexity or cost of enterprise SaaS solutions.

## Table of Contents

- [Project Overview](#project-overview)
- [Core Features](#core-features)
- [Non-Goals](#non-goals)
- [Architecture Overview](#architecture-overview)
- [Domain Design](#domain-design)
- [API Design](#api-design)
- [Deployment](#deployment)
- [Future Roadmap](#future-roadmap)

---

## Project Overview

### What is Gatehouse?

Gatehouse is a feature flag management system designed to run in a single Docker container within your infrastructure. It provides a simple HTTP API for evaluating feature flags and an authenticated admin interface for managing them. Unlike enterprise platforms, Gatehouse prioritizes simplicity, determinism, and architectural clarity over extensive feature coverage.

### Who is it for?

- Small engineering teams (5-50 engineers) managing internal products
- Internal platform teams requiring feature flag primitives without operational overhead
- Organizations needing feature flag control within their private infrastructure
- Teams that value code clarity and maintainability over framework magic

This project is **not** intended for SaaS businesses managing flags across thousands of customers or organizations requiring real-time analytics and complex targeting rules.

### Why it exists

Existing feature flag solutions occupy two extremes:

1. **Enterprise SaaS platforms** (LaunchDarkly, Split.io, Statsig): Powerful but expensive, operationally complex, and introduce external dependencies for critical infrastructure
2. **DIY solutions**: Teams often build ad-hoc flag systems that lack proper abstraction, making them fragile and expensive to maintain

Gatehouse bridges this gap by providing a clean, self-hosted solution optimized for teams that understand their flag requirements and value maintainability over automatic complexity-handling.

### Core Philosophy

**Simplicity**: Every component should be understandable by a senior engineer in 30 minutes. Novel concepts are avoided in favor of well-known patterns.

**Determinism**: Flag evaluation must be reproducible—the same user identifier always receives the same treatment. This eliminates the cognitive burden of explaining to stakeholders why "Alice didn't see the feature yesterday but does today."

**Self-Hosted**: All data remains within your infrastructure. No external calls during evaluation. No complex vendor lock-in scenarios.

**Clean Architecture**: Clear separation between domain logic, application orchestration, and infrastructure concerns. This enables straightforward testing, modification, and extension.

---

## Core Features

### v1 Scope

#### Feature Flag CRUD

- Create, read, update, and delete feature flags via authenticated HTTP endpoints
- Flag metadata: name, description, enabled/disabled state
- Per-environment configuration support

#### Deterministic Percentage Rollout

- Roll out flags to a percentage of users using consistent hashing (Murmurhash or similar)
- Given a user ID and flag name, evaluation always produces the same result
- No random seeds, RNG initialization, or probabilistic inconsistency
- Mathematically straightforward: `hash(user_id + flag_name) % 100 < rollout_percentage`

#### Environment Support

- Three environments: Development, Staging, Production
- Each flag can be independently configured per environment
- Environment variables control which environment the SDK targets

#### JWT-Based Admin Authentication

- Issue JWTs for administrative actions
- Simple secret-key based signing (HMAC-SHA256)
- No complex credential management or auth services to operate
- Admin authentication required for all create/update/delete operations

#### SDK-Style Evaluation Endpoint

- `/evaluate` endpoint accepts user identifier and returns flag evaluations
- Structured JSON response
- Designed to be called from client SDKs (backend SDKs only in v1)

#### Docker-Based Deployment

- Single Docker image with PostgreSQL/SQLite bundled or externalized
- Environment-variable configuration
- Ready to deploy to any container orchestration platform (Kubernetes, Docker Compose, etc.)

---

## Non-Goals

These capabilities are **intentionally excluded** from v1 and guided future planning:

### Multi-Tenant SaaS

Gatehouse assumes a single tenant per deployment. The data model, authentication, and API are not designed to safely isolate multiple organizations within a single instance.

### Real-Time Streaming Updates

Flag evaluation does not stream real-time updates to clients. Clients poll the evaluation endpoint or periodically refresh cached evaluations. This simplifies the architecture and removes the need for long-lived WebSocket connections or pub/sub systems.

### Complex Rule Engine

No rule language, DSL, or ad-hoc attribute-based targeting. Flag evaluation is:

- Enabled/disabled globally
- Percentage-based rollout targeting
- Environment-specific configuration

Teams requiring complex rules (e.g., "enable for users in region X with subscription tier Y") should compose this logic in their application layer or use a more sophisticated platform.

### Experiment Analytics

No built-in analytics or A/B test framework. Flag evaluation does not emit metrics or events. Teams should instrument flag usage in their monitoring and analytics systems.

### Multi-Region Distribution

Single deployment instance. Replication, failover, and multi-region rollouts are outside scope.

---

## Architecture Overview

Gatehouse follows a clean architecture pattern with clear separation of concerns:

```
┌─────────────────────────────────────┐
│         API / HTTP Layer            │  ← Frameworks, routing, serialization
├─────────────────────────────────────┤
│      Application / Use Cases        │  ← Orchestration, transaction boundaries
├─────────────────────────────────────┤
│         Domain / Entities           │  ← Feature flag logic, evaluation rules
├─────────────────────────────────────┤
│     Infrastructure / Persistence    │  ← Database, external services
└─────────────────────────────────────┘
```

### Layer Responsibilities

**API Layer**: HTTP handler registration, request/response serialization, status codes, middleware (authentication, logging).

**Application Layer**: Use cases such as "CreateFlagUseCase", "EvaluateFlagUseCase". Coordinates domain logic and persistence. Defines transaction boundaries. Contains zero business rules—purely orchestrates domain and infrastructure.

**Domain Layer**: `FeatureFlag` entity, evaluation logic, hashing algorithm, state transitions. No knowledge of HTTP, databases, or external services. Entirely deterministic and testable without any infrastructure.

**Infrastructure Layer**: Database drivers, queries, schema management. Adapters to external systems (if any). Implements repository interfaces defined in the domain.

### Dependency Rules

- **API depends on**: Application, Domain (for response models only)
- **Application depends on**: Domain, Infrastructure (for repositories)
- **Domain depends on**: Nothing (only standard library)
- **Infrastructure depends on**: Domain (for entity definitions and repository interfaces)

**Invalid dependencies**: Domain cannot depend on Application, API, or Infrastructure. This ensures the core logic is independent of implementation details.

---

## Domain Design

### FeatureFlag Entity

A `FeatureFlag` is the core domain entity representing a single feature flag.

```
FeatureFlag:
  - id: UUID
  - name: string (unique per environment)
  - description: string
  - environments: Map<Environment, EnvironmentConfig>

EnvironmentConfig:
  - enabled: boolean
  - rolloutPercentage: int (0-100)
```

### Deterministic Evaluation

Evaluation is a pure function:

```
evaluate(featureFlag: FeatureFlag, userId: string, environment: Environment): boolean
  config = featureFlag.environments[environment]
  if (!config.enabled) return false

  hash = murmurhash(userId + featureFlag.name)
  percentage = hash % 100
  return percentage < config.rolloutPercentage
```

**Key properties**:

- **Deterministic**: Same inputs always produce the same output. Calling `evaluate(flag, "alice", prod)` 1000 times returns the same boolean.
- **Uniform distribution**: The hash function distributes across the 0-100 range uniformly. If rollout is 50%, approximately 50% of users receive `true`.
- **Independent**: Different flags hash independently. A user included in flag-A's 30% rollout may or may not be in flag-B's 30% rollout.

### Why Hashing Instead of Randomness?

Randomness introduces cognitive burden and operational complexity:

1. **Reproducibility**: With randomness, different SDK versions or evaluation replays produce different results. This breaks debugging and audit trails.
2. **User experience**: Customers notice flags flickering on/off within the same session if evaluation is non-deterministic.
3. **Testing**: Flagged code paths become probabilistically uncovered, complicating test reliability.

Hashing trades the flexibility of "truly random" rollouts for the stability of "consistent" rollouts. In practice, percentage-based hashing is sufficiently random for rollout purposes.

---

## API Design

### Admin Endpoints

All admin endpoints require valid JWT authentication via `Authorization: Bearer <token>` header.

#### Create Flag

```
POST /admin/flags
Content-Type: application/json
Authorization: Bearer <jwt>

{
  "name": "new_dashboard",
  "description": "Rollout new dashboard UI",
  "environments": {
    "development": { "enabled": true, "rolloutPercentage": 100 },
    "staging": { "enabled": true, "rolloutPercentage": 50 },
    "production": { "enabled": false, "rolloutPercentage": 0 }
  }
}

Response: 201 Created
{
  "id": "uuid",
  "name": "new_dashboard",
  "description": "Rollout new dashboard UI",
  "environments": { ... },
  "createdAt": "2026-02-22T10:00:00Z",
  "updatedAt": "2026-02-22T10:00:00Z"
}
```

#### Get Flag

```
GET /admin/flags/{flag_id}
Authorization: Bearer <jwt>

Response: 200
{ ... flag object ... }
```

#### List Flags

```
GET /admin/flags
Authorization: Bearer <jwt>

Response: 200
{
  "flags": [ ... ],
  "total": 42,
  "page": 1,
  "pageSize": 50
}
```

#### Update Flag

```
PUT /admin/flags/{flag_id}
Content-Type: application/json
Authorization: Bearer <jwt>

{
  "description": "Updated description",
  "environments": { ... }
}

Response: 200
{ ... updated flag object ... }
```

#### Delete Flag

```
DELETE /admin/flags/{flag_id}
Authorization: Bearer <jwt>

Response: 204 No Content
```

### SDK Evaluation Endpoint

No authentication required. Called by client applications to evaluate flags.

```
POST /evaluate
Content-Type: application/json

{
  "userId": "user123",
  "flags": ["new_dashboard", "experimental_checkout"],
  "environment": "production"
}

Response: 200
{
  "flags": {
    "new_dashboard": true,
    "experimental_checkout": false
  }
}
```

**Optional batch evaluation**: If multiple flags are requested, evaluate all in a single shared lookup. If a single flag is not found, it is treated as `enabled: false, rolloutPercentage: 0` (i.e., returns `false`).

### Authentication Model

#### JWT Issuance

A private admin endpoint (or CLI tool) issues JWTs:

```
POST /admin/auth/issue
Content-Type: application/json

{
  "adminSecret": "<secret>"
}

Response: 200
{
  "token": "eyJhbGc...",
  "expiresAt": "2026-02-24T10:00:00Z"
}
```

#### JWT Validation

All subsequent requests include the token in the `Authorization` header. The server validates the signature and expiration. Tokens are short-lived (e.g., 24-48 hours) to limit the impact of token leakage.

---

## Deployment

### Docker Compose Setup

A minimal `docker-compose.yml` for local development:

```yaml
version: "3.8"
services:
  gatehouse:
    image: gatehouse:latest
    ports:
      - "8080:8080"
    environment:
      DATABASE_URL: sqlite:///data/gatehouse.db
      ADMIN_SECRET: dev-secret-key
      ENVIRONMENT: development
    volumes:
      - ./data:/data
```

For production, swap `DATABASE_URL` to point to a managed PostgreSQL instance:

```
DATABASE_URL: postgresql://user:password@postgres-host:5432/gatehouse
```

### Environment Variables

| Variable           | Default                       | Purpose                           |
| ------------------ | ----------------------------- | --------------------------------- |
| `DATABASE_URL`     | `sqlite:///data/gatehouse.db` | Connection string for persistence |
| `ADMIN_SECRET`     | (required)                    | Secret key for JWT signing        |
| `PORT`             | `8080`                        | HTTP server listen port           |
| `ENVIRONMENT`      | `development`                 | Deployment environment context    |
| `JWT_EXPIRY_HOURS` | `48`                          | JWT token lifetime in hours       |
| `LOG_LEVEL`        | `info`                        | Application logging verbosity     |

### Database Choice (v1)

**SQLite** is the default for v1 deployments:

- Zero operational overhead for small teams
- Single file persistence (easily backed up)
- Sufficient concurrency for typical flag evaluation patterns

For deployments exceeding SQLite's concurrency limits, migrate to PostgreSQL by changing `DATABASE_URL`.

---

## Future Roadmap

### Planned Enhancements

#### Redis Caching (v1.1)

Cache flag evaluations in Redis to reduce database queries. Implement cache invalidation on flag updates. Optional—teams satisficed with SQLite performance can skip this.

#### Rule-Based Targeting (v2)

Extend beyond percentage rollouts to support:

- Attribute-based conditions (e.g., "enable for users in region:US")
- Time windows (e.g., "enable between 9am-5pm UTC")
- User list inclusions/exclusions

Include a simple expression language or JSON-based rule format.

#### Audit Logs (v1.5)

Log all flag mutations (create, update, delete) with:

- Timestamp
- Admin identity (from JWT subject claim)
- Old/new values
- Query audit (evaluate calls, by sample rate)

#### Metrics Collection (v2)

Emit structured logs or push to a metrics backend (StatsD, OpenTelemetry) tracking:

- Flag evaluation counts and percentiles
- Admin API latency
- Cache hit rates (if Redis enabled)

Allow teams to wire this into their observability stack without mandatory dependencies.

#### Client SDKs (v1.2)

Provide official SDKs for popular languages:

- Go (backend)
- Python (backend)
- JavaScript/TypeScript (backend/Node.js only in v1)

SDKs bundle flag evaluation logic and provide optional in-process caching.

---

## Getting Started

_(Deployment and development instructions will be added in separate documentation.)_

- Timestamp
- Admin identity (from JWT subject claim)
- Old/new values
- Query audit (evaluate calls, by sample rate)

#### Metrics Collection (v2)

Emit structured logs or push to a metrics backend (StatsD, OpenTelemetry) tracking:

- Flag evaluation counts and percentiles
- Admin API latency
- Cache hit rates (if Redis enabled)

Allow teams to wire this into their observability stack without mandatory dependencies.

#### Client SDKs (v1.2)

Provide official SDKs for popular languages:

- Go (backend)
- Python (backend)
- JavaScript/TypeScript (backend/Node.js only in v1)

SDKs bundle flag evaluation logic and provide optional in-process caching.

---

## Getting Started

_(Deployment and development instructions will be added in separate documentation.)_
_(Deployment and development instructions will be added in separate documentation.)_

## Contributing

Contributions follow the principles laid out in this document: clarity, determinism, and clean architecture. See `CONTRIBUTING.md` for detailed guidelines.

## License

See `LICENSE` file for terms.
