# Tarasol SignalR Events Contract (`/hubs/notifications`)

**Transport:** WebSocket / Server-Sent Events / Long Polling over HTTPS (`WSS`)
**Authentication:** `Authorization: Bearer <accessToken>` or query string `?access_token=<accessToken>`
**Automatic Groups on Connect:**
- `user:{userId}`
- `dept:{departmentId}`
- `sec:{sectionId}`
- `it-admins` (only when `is_admin_app = true` / `ItSystemAdmin`)

> **Scoping Rule (`M3-S01`):** For confidential correspondences (`SecrecyLevel >= Secret`) or personal routings (`ToEmployeeId != null`), `RoutingReceived` and `SlaWarning` are broadcast **only** to `user:{targetUserId}` (and authorized delegates' `user:{delegateId}`), never to `dept:{id}` or `sec:{id}`.

## Server-to-Client Events

| Event Name | Target Group | Payload JSON Schema |
| :--- | :--- | :--- |
| `RoutingReceived` | `user:{targetUserId}` (or `sec:{secId}` / `dept:{deptId}` only when non-secret group routing) | `{ TargetUserId, TargetDepartmentId, TargetSectionId, routingId, correspondenceId, registryNumber, subject, fromUserName, isPrimary, replyRequired, dueDateUtc, serverTimestampUtc }` |
| `ReplyPosted` | `user:{senderUserId}` | `{ TargetUserId, routingId, correspondenceId, registryNumber, authorName, serverTimestampUtc }` |
| `SlaWarning` | `user:{assigneeUserId}` / delegates (or group when non-secret & unassigned) | `{ TargetUserId, TargetDepartmentId, TargetSectionId, routingId, correspondenceId, registryNumber, subject, dueDateUtc, workdaysRemaining, isOverdue, escalationLevel, delegated?, serverTimestampUtc }` |
| `DocumentExpiring` | `user:{targetUserId}` (archivists, owner dept managers, archiver) | `{ TargetUserId, correspondenceId, registryNumber, boxNumber, retentionExpiryHijriYear, serverTimestampUtc }` |
| `SessionRevoked` | `user:{userId}` | `{ sessionId?, reason, serverTimestampUtc }` |
| `SecurityAlert` | `it-admins` (also mapped from `SecurityTamperAlert` & `SecurityPinLockout` outbox types) | `{ category, jobType?/userId?/attachmentId?, message/reason, occurredAtUtc }` |
| `SecurityPinLockout` *(Outbox → `SecurityAlert`)* | `it-admins` & `user:{userId}` | `{ TargetUserId, BroadcastToItAdmins, category: "SecurityPinLockout", userId, message, occurredAtUtc }` |
| `InboxCountsChanged` | `user:{userId}` | `{ TargetUserId, reason?, serverTimestampUtc }` |
| `BrandingUpdated` | **All connected clients** (`Clients.All`) | `{ etag?, authorityNameAr?, updatedAtUtc }` |
| `SignatureStatusChanged` | `user:{userId}` / `it-admins` | `{ userId, certificateSerial?, status, updatedAtUtc }` |
| `PermissionsUpdated` | `user:{userId}` (when role/override changes) | `{ TargetUserId, reason, serverTimestampUtc }` |
