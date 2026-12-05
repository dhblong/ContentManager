# SETTINGS.md

Version: 2.0

Module: Settings

Purpose:

Centralized configuration management for:

- Application Settings
- User Preferences
- Website Settings
- AI Providers
- Publish Providers
- Storage Providers
- Runtime Configuration
- Security Configuration

Settings Module acts as the single source of configuration access for the entire application.

---

# Design Principles

Settings are divided into four categories:

```text
Persistence
    ↓
Database (D1)

Runtime
    ↓
Memory

Secrets
    ↓
Credential Manager

UI Preferences
    ↓
AppData
```

Golden Rule:

```text
Database
    = Source of Truth

Memory
    = Runtime Configuration

Credential Manager
    = Secret Storage

AppData
    = Local User Preferences
```

---

# Architecture Overview

```text
                ┌────────────────────┐
                │       D1           │
                └─────────┬──────────┘
                          │
                          ▼

                ┌────────────────────┐
                │ SettingsRepository │
                └─────────┬──────────┘
                          │
                          ▼

                ┌────────────────────┐
                │   SettingsStore    │
                │     (Memory)       │
                └─────────┬──────────┘
                          │

      ┌───────────────────┼────────────────────┐

      ▼                   ▼                    ▼

 Content Module     Publish Module       AI Module

      ▼                   ▼                    ▼

                    UI Layer
```

---

# Solution Structure

```text
ContentManager.Modules.Settings

├── Entities
│
├── Contracts
│
├── Controllers
│
├── Services
│
├── Repositories
│
├── Events
│
├── Validators
│
└── Views
```

---

# Database Tables

```text
SYSTEM_SETTINGS

SETTING_CATEGORIES

WEBSITES

WEBSITE_SETTINGS

AI_PROVIDERS

PUBLISH_PROVIDERS

SECRET_REFERENCES

SETTINGS_STATE
```

---

# Database Schema

---

## SETTING_CATEGORIES

Purpose:

Group system settings.

Fields:

```text
Id

Code

Name
```

Examples:

```text
GENERAL

APPEARANCE

SECURITY

ADVANCED
```

---

## SYSTEM_SETTINGS

Purpose:

Store global application configurations.

Fields:

```text
Id

CategoryId

Key

Value

DataType

IsEncrypted

UpdatedAt
```

Examples:

```text
Theme

Language

AutoUpdate

LogLevel

RememberTabs
```

---

## WEBSITES

Purpose:

Manage multiple websites.

Fields:

```text
Id

Name

BaseUrl

IsActive

CreatedAt
```

Examples:

```text
Blog A

Company Site

News Portal
```

---

## WEBSITE_SETTINGS

Purpose:

Store per website configurations.

Fields:

```text
Id

WebsiteId

Key

Value

DataType

UpdatedAt

Website database connection metadata is stored with its website profile:
host, port, database name, username, and whether TLS is required. The password
is stored separately in Windows Credential Manager, keyed by website ID.
```

Examples:

```text
DefaultCategory

DefaultLanguage

PublishMode
```

---

## AI_PROVIDERS

Purpose:

Store AI provider configurations.

Fields:

```text
Id

WebsiteId

ProviderName

Model

MaxTokens

Temperature

IsEnabled

UpdatedAt
```

Examples:

```text
OpenAI

Gemini

Claude

DeepSeek
```

---

## PUBLISH_PROVIDERS

Purpose:

Store content publishing configurations.

Fields:

```text
Id

WebsiteId

ProviderType

Endpoint

Username

IsEnabled

UpdatedAt
```

Examples:

```text
WordPress

Ghost

CustomApi

StaticSite
```

---

## SECRET_REFERENCES

Purpose:

Map provider to credential vault.

Fields:

```text
Id

Provider

CredentialKey

UpdatedAt
```

Examples:

```text
AI_OPENAI

AI_GEMINI

WP_SITE_A

R2_STORAGE
```

---

## SETTINGS_STATE

Purpose:

Control versioning and refresh detection.

Fields:

```text
Id

Version

UpdatedAt
```

Example:

```text
Version = 152
```

Every settings update increments version.

---

## Runtime D1 schema

The application uses the `content_manager` database. On its first D1 request,
it looks up that database by name and creates it when absent. The runtime
repository then creates `system_settings` and `settings_state` with
`CREATE TABLE IF NOT EXISTS`.

All application settings, including general, appearance, logging, AI,
publishing, storage-provider, security, and website settings, are stored as
serialized values in `system_settings`; they do not currently use the separate
conceptual tables listed above. Website database connection metadata is part of
the serialized website profile. The Cloudflare D1 AccountId is stored locally
in `%AppData%\ContentManager\settings.json`. D1 API tokens, AI/publishing
credentials, website database passwords, and R2 access keys and secrets remain
in Windows Credential Manager. Authentication profiles and audit entries
remain local and are not created in D1.

The settings UI exposes MySQL/MariaDB connection configuration and a read-only
connection check. TLS certificate and hostname verification are enabled by
default; the check runs `SELECT 1` and does not modify the remote website
database.

Settings JSON backup version 3 separates the local Cloudflare AccountId from
the optional `d1` section. The D1 section is included when D1 settings are
loaded; otherwise it is `null`. Importing a local-only backup does not modify
D1 settings. Backups never include API tokens, access keys, secret keys, or
passwords. Version 1 and 2 backups remain importable; their local application
settings are migrated into D1.

---

# Memory Architecture

Settings must be loaded into memory during startup.

Runtime access MUST use memory.

Never query database directly from ViewModels.

---

# ContentManager.Memory

```text
Settings

├── GeneralSettingsStore

├── AppearanceSettingsStore

├── SecuritySettingsStore

├── WebsiteSettingsStore

├── AiProviderSettingsStore

├── PublishProviderSettingsStore

└── SettingsStore
```

---

# Settings Store

Interface:

```csharp
public interface ISettingsStore
{
    GeneralSettings General { get; }

    AppearanceSettings Appearance { get; }

    SecuritySettings Security { get; }

    IReadOnlyList<WebsiteSettings> Websites { get; }

    IReadOnlyList<AiProviderSettings> AiProviders { get; }

    IReadOnlyList<PublishProviderSettings> PublishProviders { get; }
}
```

Lifetime:

```text
Singleton
```

---

# Configuration Center

All modules should access configuration through:

```csharp
IConfigurationCenter
```

Instead of:

```csharp
ISettingsStore

ICurrentSession

IWebsiteContext
```

Purpose:

Provide a single entry point for runtime configuration.

---

# Settings Categories

---

## General

Fields:

```text
Language

AutoSave

AutoUpdate

StartupPage

DefaultWebsite

CheckUpdatesOnStartup
```

The application interface is Vietnamese-only (`vi-VN`). Website content
language remains an independent setting.

Storage:

```text
D1
```

Runtime:

```text
SettingsStore
```

---

## Appearance

Fields:

```text
Theme

FontSize

SidebarCollapsed

CompactMode

RememberTabs
```

Storage:

```text
AppData

D1
```

Runtime:

```text
AppearanceSettingsStore
```

---

## Security

Fields:

```text
SessionTimeout

EnableEncryption

LockAfterIdle
```

The Auth master password is stored in the local DPAPI-protected security store.
The application requires sign-in at every startup; there is no remember-login
option or inactivity timeout. Manual locking remains available. Legacy
`SessionTimeout` and `LockAfterIdle` values are retained for compatibility but
do not trigger automatic locking.

Storage:

```text
D1
```

Runtime:

```text
SecuritySettingsStore
```

---

## AI Providers

Fields:

```text
Provider

Model

Temperature

MaxTokens

Enabled
```

Secret Storage:

```text
Credential Manager
```

Runtime:

```text
AiProviderSettingsStore
```

---

## Publish Providers

Fields:

```text
ProviderType

Endpoint

Username

Enabled
```

Secret Storage:

```text
Credential Manager
```

Runtime:

```text
PublishProviderSettingsStore
```

---

## Websites

Fields:

```text
Name

BaseUrl

DefaultCategory

DefaultLanguage

PublishProvider
```

Runtime:

```text
WebsiteSettingsStore
```

---

# Secret Management

Secrets must NEVER be stored in:

```text
Database

JSON

Configuration Files

Source Code
```

Examples:

```text
OpenAI Api Key

Gemini Api Key

Claude Api Key

Cloudflare Token

WordPress Password

AWS Secret

R2 Secret
```

---

# Allowed Secret Storage

```text
Windows Credential Manager
```

Interfaces:

```csharp
ICredentialStore
```

Implementation:

```csharp
WindowsCredentialStore
```

---

# User Preference Storage

Location:

```text
%AppData%\ContentManager\
```

File:

```text
settings.json
```

Contains:

```text
Cloudflare D1 AccountId
```

Application settings such as theme, layout, provider profiles, and log level
are stored in D1. Authentication profiles/audit records and provider secrets
use their dedicated protected local stores.

---

# Startup Flow

```text
Application Start
      ↓

Load System Settings
      ↓

Load Websites
      ↓

Load AI Providers
      ↓

Load Publish Providers
      ↓

Populate SettingsStore
      ↓

Application Ready
```

---

# Save Flow

```text
Settings Screen
      ↓

SettingsController
      ↓

SettingsService
      ↓

Update Memory
      ↓

Save Database
      ↓

Increase Version
      ↓

Publish Event
```

---

# Refresh Strategy

Purpose:

Detect settings changes from other clients.

---

# Version Check

Every:

```text
30 seconds
```

or

```text
60 seconds
```

Application checks:

```text
SETTINGS_STATE.Version
```

---

If:

```text
Database Version
>
Memory Version
```

Then:

```text
Reload Settings
```

---

# Realtime Strategy (Future)

```text
Settings Change
      ↓

Cloudflare Worker
      ↓

WebSocket
      ↓

Desktop Client
      ↓

Reload Memory
```

---

# Event Definitions

```csharp
SettingsChangedEvent
```

---

```csharp
ThemeChangedEvent
```

---

```csharp
WebsiteChangedEvent
```

---

```csharp
AiProviderChangedEvent
```

---

```csharp
PublishProviderChangedEvent
```

---

# Cache Policy

Allowed:

```text
Theme

Language

Websites

Permissions

Categories

AI Configurations

Publish Configurations
```

---

Forbidden:

```text
Passwords

Api Keys

JWT

Refresh Tokens

Secrets
```

---

# UI Screens

```text
SettingsHomeView

GeneralSettingsView

AppearanceSettingsView

SecuritySettingsView

AiProviderSettingsView

PublishProviderSettingsView

WebsiteSettingsView

BackupSettingsView

AdvancedSettingsView
```

---

# Controller Structure

```text
SettingsController

GeneralSettingsController

AppearanceSettingsController

SecuritySettingsController

AiSettingsController

PublishSettingsController

WebsiteSettingsController
```

---

# Services

```text
SettingsService

ConfigurationCenter

SecretService

ThemeService

BackupService
```

---

# Definition Of Done

A settings feature is complete only when:

✅ Entity

✅ DTO

✅ Validator

✅ Repository

✅ Service

✅ Controller

✅ SettingsStore

✅ Events

✅ Unit Tests

✅ Integration Tests

✅ UI Screen

✅ Refresh Strategy

exist together.

---

# Golden Rules

Rule 1

```text
All modules read settings from Memory.
```

Rule 2

```text
Database is only used for persistence.
```

Rule 3

```text
Secrets belong to Credential Manager.
```

Rule 4

```text
Runtime configuration belongs to SettingsStore.
```

Rule 5

```text
No ViewModel may access SettingsRepository directly.
```

Rule 6

```text
Configuration access must go through IConfigurationCenter.
```

Final Principle:

Database stores configuration.

Memory serves configuration.

Credential Manager protects configuration.

UI consumes configuration.