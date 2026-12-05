# SECURITY.md

Version: 1.0

Module: Security

Purpose:

Provide local authentication,
application protection,
secret management,
encryption,
and session locking
for a single-user desktop application.

This module replaces traditional Auth modules.

No Users.
No Roles.
No Permissions.

Only application owner authentication.

---

# Design Principles

Application is designed for:

```text
Single User

Single Owner

Desktop Environment
```

Security goals:

```text
Protect Secrets

Protect Settings

Protect Content

Protect Publish Credentials

Protect AI Credentials
```

---

# Responsibilities

Security Module manages:

✅ Master Password

✅ Application Unlock

✅ Password Change

✅ Secret Encryption

✅ Session Lock

✅ Credential Storage

✅ Security Audit

---

# Architecture

```text
Application Startup

         ↓

Security Controller

         ↓

Security Service

         ↓

Security Profile

         ↓

Credential Manager

         ↓

Memory Session
```

---

# Project Structure

```text
ContentManager.Modules.Security

├── Entities
│
├── Contracts
│
├── Controllers
│
├── Services
│
├── Encryption
│
├── Validators
│
├── Events
│
└── Views
```

---

# Local Security Store

```text
%AppData%\ContentManager\Security\security.dat
```

The file contains the security profile and at most 500 audit entries. The
complete payload is encrypted with Windows DPAPI for the current Windows user.
It is not stored in Cloudflare D1.

## Security profile

Purpose:

Contains master authentication data in the DPAPI-encrypted local store.

Fields:

```text
Id

PasswordHash

PasswordSalt

PasswordHint

AutoLockMinutes (legacy; retained when reading older profiles and ignored)

CreatedAt

LastLoginAt

LastPasswordChangedAt

FailedAttempts

LockoutUntil

IsLocked
```

## Security audit log

Purpose:

Audit security actions in the encrypted local store, retaining the newest 500
entries.

Fields:

```text
Id

Action

Description

CreatedAt
```

Examples:

```text
Login Success

Login Failed

Password Changed

Secrets Updated

Application Locked

Application Unlocked
```

---

# Password Storage

Passwords must NEVER be stored in plain text.

Allowed:

```text
PBKDF2

Argon2
```

Recommended:

```text
PBKDF2
```

Implementation:

```csharp
PBKDF2-SHA256, 600,000 iterations, random 16-byte salt
```

---

# Security Profile

Entity

```csharp
public class SecurityProfile
{
    public Guid Id { get; set; }

    public string PasswordHash { get; set; }

    public string PasswordSalt { get; set; }

    public string PasswordHint { get; set; }

    public int AutoLockMinutes { get; set; } // Legacy; not used for automatic locking.

    public bool IsLocked { get; set; }

    public DateTimeOffset? LockoutUntil { get; set; }
}
```

---

# First Run Flow

```text
Application Start
       ↓

Security Profile Exists ?
       ↓

No
       ↓

Create Master Password
       ↓

Confirm Password
       ↓

Create Security Profile
       ↓

Login Success
```

---

# Startup Flow

```text
Application Start
       ↓

Security Profile Exists ?
       ↓

No
       ↓

Create Master Password
       ↓
Open Shell
```

When a security profile already exists, show the login screen and require the
master password on every application startup. Do not skip login using a
remembered ticket.

---

# Login Flow

```text
Enter Password
       ↓

Verify Hash
       ↓

Success
       ↓

Create Session
       ↓

Open Application
```

---

# Session Architecture

Runtime session lives in Memory.

Project:

```text
ContentManager.Memory
```

Structure:

```text
Session

├── IsAuthenticated

├── LoginTime

├── LastActivity

├── IsLocked
```

Interface:

```csharp
ISecuritySession
```

---

The application does not automatically lock or require the password again
after a period of inactivity. The owner can still lock it manually from the
Security settings. `AutoLockMinutes` in existing local profiles is retained
for compatibility and ignored.

---

# Failed Login Throttling

After five consecutive incorrect attempts, password login is temporarily
rejected for 30 seconds. Further failures increase the delay exponentially,
capped at five minutes. A successful password login resets the failure count.

---

# Lock Screen

User sees:

```text
Application Locked

Password

[ Unlock ]
```

Content remains loaded.

Only UI access is blocked.

---

# Secret Management

Secrets include:

```text
OpenAI Keys

Gemini Keys

Claude Keys

DeepSeek Keys

Cloudflare Tokens

WordPress Passwords

AWS Secrets

R2 Secrets
```

---

# Secret Storage Rules

Secrets MUST NOT be stored in:

```text
Database

Source Code

JSON

Configuration Files
```

Forbidden.

---

# Approved Secret Storage

```text
Windows Credential Manager
```

Interface:

```csharp
ICredentialStore
```

Implementation:

```csharp
WindowsCredentialStore
```

---

# Encryption

Sensitive application data should use:

```text
DPAPI
```

Service:

```csharp
IEncryptionService
```

Implementation:

```csharp
DpapiEncryptionService
```

---

# Credential References

Database stores only references.

Example:

```text
Provider

CredentialKey
```

Example Value:

```text
OpenAI

AI_OPENAI
```

Actual Secret:

```text
Credential Manager

AI_OPENAI
    ↓
sk-xxxxxxxxxxxx
```

---

# Security Events

```csharp
LoginSucceededEvent
```

---

```csharp
LoginFailedEvent
```

---

```csharp
PasswordChangedEvent
```

---

```csharp
ApplicationLockedEvent
```

---

```csharp
ApplicationUnlockedEvent
```

---

```csharp
SecretUpdatedEvent
```

---

# Security Screens

```text
CreatePasswordView

LoginView

LockScreenView

SecuritySettingsView

ChangePasswordView
```

---

# Security Settings

```text
Master Password

Password Hint

Auto Lock

Change Password

Security Logs
```

---

# Controllers

```text
SecurityController

AuthenticationController

LockController

SecretController
```

---

# Services

```text
SecurityService

AuthenticationService

CredentialStore

EncryptionService

AuditService
```

---

# Startup Sequence

```text
Load Security Profile
         ↓

Validate Authentication
         ↓

Create Session
         ↓

Load Settings
         ↓

Load Workspace
         ↓

Show Main Shell
```

---

# Logout Sequence

```text
Logout
      ↓

Clear Session
      ↓

Clear Memory
      ↓

Remove Temporary Secrets
      ↓

Show Login Screen
```

---

# Definition Of Done

A security feature is complete only when:

✅ Entity

✅ Repository

✅ Service

✅ Controller

✅ Validation

✅ Logging

✅ Unit Test

✅ Integration Test

exist together.

---

# Golden Rules

Rule 1

```text
Only one application owner exists.
```

Rule 2

```text
Passwords must be hashed.
```

Rule 3

```text
Secrets belong to Credential Manager.
```

Rule 4

```text
Runtime authentication belongs to Memory.
```

Rule 5

```text
Never store secrets in Database.
```

Rule 6

```text
All security actions must be auditable.
```

Final Principle:

Protect the application.

Protect the secrets.

Protect the content.

Trust nothing stored in plain text.