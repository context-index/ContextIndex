-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
-- SPDX-FileCopyrightText: 2026 Husam Ebish
-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
-- Stored responses of mutating requests, per merchant and idempotency key (ADR-0007). Rows expire after 24 hours.
create table payments.idempotency_keys
(
    merchant_id         uuid         not null references payments.merchants (id),
    key                 varchar(255) not null,
    request_fingerprint char(64)     not null,
    response_json       jsonb        not null,
    created_at          timestamptz  not null default now(),
    expires_at          timestamptz  not null,
    primary key (merchant_id, key)
);

create index ix_idempotency_keys_expires_at on payments.idempotency_keys (expires_at);

-- Transactional outbox for webhook events (ADR-0012): written in the same transaction as the state change.
create table payments.outbox_events
(
    id            bigint generated always as identity primary key,
    event_type    varchar(100) not null,
    aggregate_id  uuid         not null,
    payload_json  jsonb        not null,
    created_at    timestamptz  not null default now(),
    dispatched_at timestamptz
);

create index ix_outbox_events_pending on payments.outbox_events (created_at) where dispatched_at is null;
