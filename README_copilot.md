# PhoneBox Remote Approval for GitHub Copilot CLI

## 1. Overview

This document describes the **proposed** design of **Remote Approval**, an extension of the existing PhoneBox integration for GitHub Copilot CLI. Parts of it, such as the persistence requirements in section 9, are not implemented yet.

The current integration allows users to monitor Copilot CLI activity through PhoneBox notifications and widgets, and to respond to Copilot CLI permission requests from the phone. Its approval store is in memory only: requests do not persist across an agent restart, and the bridge denies a request the agent no longer knows.

Remote Approval, as designed here, lets users approve or reject Copilot CLI permission requests directly from their smartphone.

The integration will support:

- Remote approval of permission requests.
- Remote rejection of permission requests.
- Automatic push notifications.
- Automatic navigation to the Approvals tab.
- Pending approval management.
- Request expiration and automatic rejection.
- Multiple concurrent Copilot CLI sessions.
- Approval audit history.

### Default configuration

| Setting | Value |
|---|---|
| Approval mode | `all` |
| Approval timeout | `120 seconds` |
| Timeout action | `deny` |
| Default decision | `deny` |
| Approval scope | Single request |
| Multiple sessions | Supported |
| Remote control | Approve / Decline |

## 2. Existing implementation

The current integration consists of:

```text
docs/
├── COPILOT-CLI.md
├── copilot-cli-bridge.py
└── copilot-cli-page.json
```

### Existing functionality

`copilot-cli-bridge.py`:

- Receives Copilot CLI lifecycle events.
- Sends status updates to the PhoneBox webhook API.
- Supports notifications.
- Uses Python standard library only.
- Supports Windows, Linux, macOS and WSL2.

Existing states:

- Working
- Turn finished
- Needs attention

Existing PhoneBox integration:

- Pushed value widget.
- Notifications widget.
- Webhook authentication.
- HTTPS certificate fingerprint validation for WSL2 NAT.

The current implementation is read-only and cannot respond to Copilot CLI permission requests.

## 3. Target architecture

```text
                 GITHUB COPILOT CLI
                         |
                         |
                  permissionRequest
                         |
                         v
                 PYTHON BRIDGE
                         |
                  Generate UUID
                         |
                         |
                  POST REQUEST
                         |
                         v
                  PHONEBOX AGENT
                         |
                 Store pending request
                         |
                 Send push notification
                         |
                         v
                  PHONEBOX MOBILE
                         |
                  Open Approvals tab
                         |
                  Display request
                         |
                  +------+------+
                  |             |
                APPROVE       DECLINE
                  |             |
                  +------+------+
                         |
                         v
                  PHONEBOX AGENT
                         |
                  Store decision
                         |
                         v
                  PYTHON BRIDGE
                         |
                  Return hook JSON
                         |
                         v
                  COPILOT CLI
```

The Python bridge must remain on the same machine where Copilot CLI executes.

PhoneBox acts as the remote approval coordinator.

## 4. GitHub Copilot CLI integration

### 4.1 permissionRequest hook

Use the native GitHub Copilot CLI `permissionRequest` hook.

This hook executes before the normal permission engine and supports explicit decisions.

Supported output:

Allow:

```json
{
  "behavior": "allow"
}
```

Deny:

```json
{
  "behavior": "deny",
  "message": "Request rejected from PhoneBox",
  "interrupt": false
}
```

The bridge must read the event JSON from stdin and write exactly one final decision JSON object to stdout.

Do not write debug messages to stdout. Use stderr for diagnostics.

### 4.2 Hook configuration

Extend the existing:

```text
~/.copilot/hooks/phonebox.json
```

Proposed configuration:

```json
{
  "version": 1,
  "hooks": {
    "userPromptSubmitted": [
      {
        "type": "command",
        "bash": "python3 ~/.copilot/hooks/copilot-cli-bridge.py working",
        "timeoutSec": 5
      }
    ],
    "agentStop": [
      {
        "type": "command",
        "bash": "python3 ~/.copilot/hooks/copilot-cli-bridge.py finished --notify",
        "timeoutSec": 5
      }
    ],
    "notification": [
      {
        "type": "command",
        "matcher": "permission_prompt|elicitation_dialog",
        "bash": "python3 ~/.copilot/hooks/copilot-cli-bridge.py attention --notify",
        "timeoutSec": 5
      }
    ],
    "permissionRequest": [
      {
        "type": "command",
        "bash": "python3 ~/.copilot/hooks/copilot-cli-bridge.py approve",
        "timeoutSec": 135
      }
    ]
  }
}
```

Windows must also have an equivalent `powershell` command.

**Important timeout configuration:**

- PhoneBox approval deadline: 120 seconds.
- Internal bridge deadline: 120 seconds.
- Copilot hook execution timeout: 135 seconds.

The additional 15 seconds provide time for the bridge to return the denial response before Copilot terminates the hook.

The bridge must never wait indefinitely.

Copilot CLI command-hook timeouts are fail-open, so the 135-second outer timeout is a safety margin, not a replacement for the bridge's own 120-second denial mechanism.

### 4.3 Scope

Use an unfiltered `permissionRequest` hook to receive all eligible permission requests.

GitHub documents exceptions for certain permission kinds, including `read` and `hook`, which can be handled before the hook runs.

Sandbox-bypass requests require special handling: an `allow` from the hook cannot automatically approve escaping the sandbox. The CLI must retain its interactive security confirmation.

## 5. Python Bridge modifications

Modify:

```text
docs/copilot-cli-bridge.py
```

Add a new command:

```bash
python3 copilot-cli-bridge.py approve
```

Responsibilities:

1. Read the complete JSON event from stdin.
2. Validate the incoming payload.
3. Generate a cryptographically random UUID.
4. Extract the Copilot session ID and tool name.
5. Extract the relevant tool arguments.
6. Build a sanitized approval request.
7. Submit the request to PhoneBox.
8. Wait for the approval decision.
9. Enforce the 120-second deadline.
10. Return the final decision JSON to stdout.

### 5.1 Approval request payload

Proposed payload:

```json
{
  "request_id": "UUID",
  "source": "github-copilot-cli",
  "session_id": "copilot-session-id",
  "tool_name": "bash",
  "tool_args": {
    "command": "terraform apply"
  },
  "cwd": "/infra/production",
  "created_at": "ISO-8601",
  "expires_at": "ISO-8601",
  "status": "pending"
}
```

Only expose the information necessary for the user to make an informed decision.

Apply configurable redaction to sensitive arguments and paths.

Never send prompts, complete transcripts, environment variables, credentials or tool output.

### 5.2 Decision polling

The bridge waits for the PhoneBox decision.

Proposed polling interval:

```text
1 second
```

Possible results:

| Response | Bridge behavior |
|---|---|
| approved | Return `allow` |
| denied | Return `deny` |
| expired | Return `deny` |
| request not found | Return `deny` |
| connection failure | Return `deny` |
| skipped (no phone, disabled or computer in use) | No decision: `wait_for_decision` returns `None`, `main` prints nothing and Copilot CLI prompts the user |
| invalid response | Return `deny` |

### 5.3 Timeout behavior

At 120 seconds:

```json
{
  "behavior": "deny",
  "message": "Approval timed out. Automatically rejected by PhoneBox.",
  "interrupt": false
}
```

A timeout must never result in an automatic approval.

## 6. PhoneBox Agent modifications

Extend the existing webhook/API implementation.

The following endpoints are proposed API contracts. Their final paths should follow the existing PhoneBox routing conventions.

### 6.1 Create approval request

```http
POST /api/approvals
```

Registers a new pending approval.

Responsibilities:

- Validate the request.
- Authenticate the bridge.
- Generate or validate the request UUID.
- Store the pending request.
- Calculate the expiration timestamp using server time.
- Trigger a mobile push notification.
- Make the request available to the Approvals interface.

### 6.2 Retrieve approval status

```http
GET /api/approvals/{request_id}
```

Example response:

```json
{
  "request_id": "UUID",
  "status": "pending",
  "decision": null
}
```

Possible statuses:

```text
pending
approved
denied
expired
```

### 6.3 Submit approval decision

```http
POST /api/approvals/{request_id}/decision
```

Approve:

```json
{
  "decision": "approved"
}
```

Decline:

```json
{
  "decision": "denied"
}
```

The API must:

- Authenticate the PhoneBox mobile user.
- Validate the request.
- Check expiration.
- Reject duplicate decisions.
- Perform an atomic state transition.
- Record the decision timestamp.
- Notify the waiting bridge.

The mobile application must never receive the bridge webhook key.

### 6.4 List pending approvals

```http
GET /api/approvals?status=pending
```

Returns all pending requests accessible to the authenticated user.

### 6.5 Approval history

```http
GET /api/approvals/history
```

Returns completed, rejected and expired requests.

## 7. PhoneBox Mobile modifications

This is a mandatory part of the implementation.

The smartphone must receive a notification and automatically navigate to the Approvals tab when a new approval request arrives.

### 7.1 Approvals tab

Add a dedicated tab:

```text
PhoneBox
├── Dashboard
├── Notifications
├── Approvals
└── Settings
```

The Approvals tab must display:

- Pending requests.
- Tool name.
- Command or operation details.
- Working directory, when safe to display.
- Copilot session identifier.
- Request creation time.
- Remaining time.
- Approval status.

### 7.2 Approval interface

Example:

```text
GitHub Copilot CLI

Permission requested

Tool: bash

Command:
terraform apply

Directory:
/infra/production

Status: PENDING

Expires in: 01:45

[ APPROVE ]

[ DECLINE ]
```

The UI must clearly distinguish pending, approved, rejected and expired requests.

### 7.3 Automatic notification

When the PhoneBox Agent receives a new approval request, it must send a push notification.

Suggested notification:

```text
Title:
Copilot CLI – Approval required

Body:
Copilot is requesting permission to execute:
terraform apply

Action:
Open Approvals
```

The notification must include a deep-link destination:

```text
phonebox://approvals/{request_id}
```

Use the application's existing notification and deep-link infrastructure if available.

### 7.4 Automatic navigation rules

Implement notification routing for all application lifecycle states.

**Foreground**

When PhoneBox is already open:

1. Receive the new approval event.
2. Update the pending approvals list.
3. Automatically navigate to the Approvals tab.
4. Highlight the new request.
5. Refresh the remaining-time counter.

**Background**

When PhoneBox is running in the background:

1. Deliver the operating-system push notification.
2. When the user taps the notification, open PhoneBox.
3. Navigate directly to Approvals.
4. Open the corresponding request.

**Terminated**

When PhoneBox is completely closed:

1. Deliver the push notification through the configured push provider.
2. The user taps the notification.
3. PhoneBox launches.
4. The initial notification payload is processed.
5. The app navigates to Approvals.
6. The corresponding request is displayed.

Mobile operating systems do not permit an application to force itself to the foreground merely because a push notification arrived. In background or terminated states, navigation must happen following the user's interaction with the notification.

### 7.5 Multiple pending approvals

If several requests arrive:

- Keep all requests in the pending list.
- Never overwrite an existing request.
- Navigate to Approvals when a new request arrives in foreground.
- Highlight the newest request.
- Preserve the user's ability to select any pending request.

## 8. State management

Use the following state machine:

```text
              REQUEST CREATED
                     |
                     v
                  PENDING
                     |
          +----------+----------+
          |          |          |
          v          v          v
       APPROVED    DENIED    EXPIRED
```

Allowed transitions:

```text
pending -> approved
pending -> denied
pending -> expired
```

Terminal states cannot be modified.

The backend is the source of truth for request status.

All transitions must be atomic to prevent simultaneous approval, expiration and rejection from producing inconsistent results.

## 9. Database / persistence

Add an approval request entity using the existing PhoneBox persistence layer.

Proposed fields:

| Field | Type |
|---|---|
| request_id | UUID |
| session_id | String |
| source | String |
| tool_name | String |
| tool_args | JSON |
| cwd | String, nullable |
| status | Enum |
| created_at | Timestamp |
| expires_at | Timestamp |
| decided_at | Timestamp, nullable |
| decision | Enum, nullable |

Use the existing storage architecture rather than introducing a new database unnecessarily.

Pending requests must survive application restarts.

Expired and completed requests should remain available for audit history according to the application's retention policy.

## 10. Security requirements

Remote approval introduces the ability to authorize commands on a remote computer.

The implementation must enforce:

1. Authenticated mobile decisions.
2. Authenticated bridge requests.
3. TLS for remote communication.
4. One-time approval tokens/request IDs.
5. Session-bound requests.
6. Atomic state transitions.
7. Server-side expiration validation.
8. Automatic rejection after 120 seconds.
9. No approval replay.
10. Audit logging.
11. Redaction of sensitive command arguments.
12. No blanket or persistent approvals.

The existing `PHONEBOX_WEBHOOK_KEY` must remain restricted to bridge webhook authentication.

Never expose this key to the mobile application.

The bridge must return `deny` when it cannot verify a valid approval decision.

## 11. Notifications and events

Recommended internal event:

```json
{
  "event": "approval.created",
  "request_id": "UUID",
  "status": "pending"
}
```

Decision event:

```json
{
  "event": "approval.decided",
  "request_id": "UUID",
  "decision": "approved"
}
```

Expiration event:

```json
{
  "event": "approval.expired",
  "request_id": "UUID"
}
```

Use the existing PhoneBox event delivery and push notification infrastructure.

Push delivery is a notification mechanism, not the authoritative approval transport.

## 12. Configuration

Recommended bridge settings:

```bash
PHONEBOX_APPROVAL_MODE=all
PHONEBOX_APPROVAL_TIMEOUT=120
PHONEBOX_APPROVAL_POLL_INTERVAL=1
PHONEBOX_APPROVAL_PUSH=true
```

Existing configuration remains supported:

```bash
PHONEBOX_URL
PHONEBOX_WEBHOOK_KEY
PHONEBOX_WEBHOOK_KEY_FILE
PHONEBOX_CERT_SHA256
PHONEBOX_PUSH_KEY
```

Do not introduce a second authentication mechanism if the existing webhook authentication can safely support the new endpoints.

## 13. Files to modify

### Existing files

| File | Changes |
|---|---|
| `docs/copilot-cli-bridge.py` | Add approval command, request creation, polling, timeout and JSON output |
| `docs/COPILOT-CLI.md` | Document Remote Approval setup |
| `docs/copilot-cli-page.json` | Add Approvals navigation/widget if supported by the page schema |

### New logical components

The following files represent proposed responsibilities. Their actual paths must follow the existing PhoneBox source structure.

| Component | Responsibility |
|---|---|
| Approval API routes | Create, retrieve and decide requests |
| Approval service | State machine, expiration and validation |
| Approval persistence model | Store pending and completed requests |
| Approval UI component | Display request details and actions |
| Approvals navigation | Handle tab selection and deep links |
| Push notification handler | Route incoming notifications |
| Approval tests | Validate all approval scenarios |

Do not create duplicate API routers, notification services or navigation systems if equivalent components already exist.

## 14. Testing plan

### Bridge tests

- Valid approval response.
- Valid rejection response.
- 120-second timeout.
- PhoneBox unavailable.
- Invalid server response.
- Invalid hook JSON.
- Multiple concurrent requests.
- Duplicate request IDs.
- Windows and WSL2 compatibility.

### Backend tests

- Create approval.
- Retrieve approval.
- Approve pending request.
- Reject pending request.
- Reject expired request.
- Reject duplicate decision.
- Reject unauthorized decision.
- Concurrent decision attempts.
- Persistence after restart.

### Mobile tests

- Push notification received.
- Automatic navigation in foreground.
- Notification tap in background.
- Notification tap after application termination.
- Correct request opened through deep link.
- Multiple pending requests.
- Expiration displayed correctly.
- Approve and Decline actions update the interface.

### End-to-end tests

1. Start a Copilot CLI session.
2. Trigger a permission request.
3. Confirm PhoneBox receives it.
4. Confirm the smartphone receives a push notification.
5. Confirm the Approvals tab opens.
6. Approve the request.
7. Verify Copilot CLI continues execution.

Repeat with Decline and timeout.

## 15. Acceptance criteria

The implementation is complete when:

- [ ] Every eligible Copilot CLI permission request is intercepted.
- [ ] Every request creates an independent PhoneBox approval.
- [ ] The smartphone receives a push notification.
- [ ] PhoneBox automatically switches to Approvals in foreground.
- [ ] Notification tap opens Approvals in background.
- [ ] Notification tap opens Approvals after application restart.
- [ ] Approve allows only the corresponding request.
- [ ] Decline rejects only the corresponding request.
- [ ] Requests expire after 120 seconds.
- [ ] Expired requests are automatically denied.
- [ ] Concurrent requests are supported.
- [ ] Duplicate decisions are rejected.
- [ ] Unauthorized clients cannot approve requests.
- [ ] Existing Copilot status monitoring continues working.
- [ ] Existing WSL2 networking remains supported.
- [ ] Sensitive information is not unnecessarily exposed.

## 16. Implementation phases

### Phase 1 – Python Bridge

Implement `permissionRequest`, request submission, polling and timeout.

### Phase 2 – PhoneBox Backend

Implement the approval API, persistence, authentication and state machine.

### Phase 3 – PhoneBox Mobile

Implement the Approvals tab, push notification routing and automatic navigation.

### Phase 4 – Integration

Connect the bridge, backend and mobile application.

### Phase 5 – Validation

Perform security, concurrency, timeout and end-to-end testing.

---

## Official references

- [PhoneBox – Existing Copilot CLI integration](https://github.com/ersinkoc/phonebox/blob/main/docs/COPILOT-CLI.md)
- [Existing Python bridge](https://github.com/ersinkoc/phonebox/blob/main/docs/copilot-cli-bridge.py)
- [Existing PhoneBox page definition](https://github.com/ersinkoc/phonebox/blob/main/docs/copilot-cli-page.json)
- [GitHub Copilot CLI – Hooks reference](https://docs.github.com/en/copilot/reference/hooks-reference)
- [GitHub Copilot CLI – Using hooks](https://docs.github.com/en/copilot/how-tos/copilot-cli/customize-copilot/use-hooks)

**Final objective:** Transform PhoneBox from a read-only Copilot CLI monitoring integration into a secure, bidirectional remote approval system, with native smartphone notifications and direct navigation to pending approvals.