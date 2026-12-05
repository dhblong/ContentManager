# AGENTS.md

Version: 1.0

Project: Content Manager

Description:

Desktop application for Website Content Management,
Publishing, SEO Management and AI-Assisted Content Creation.

Technology Stack:

- .NET 11
- WPF
- MVVM
- CommunityToolkit.Mvvm
- EF Core
- Cloudflare D1
- Serilog
- Microsoft Dependency Injection
- Clean Architecture
- Module Monolith

---

# Architecture Principles

The system must follow:

- Clean Architecture
- Separation of Concerns
- Vertical Slice Thinking
- Reusable Components
- Testability First
- UI Independence

Business logic is the most valuable asset.

Everything else must be replaceable.

---

# Solution Structure

```text
ContentManager.sln

src/

├── ContentManager.Desktop
│
├── ContentManager.UI
│
├── ContentManager.Controllers
│
├── ContentManager.Application
│
├── ContentManager.Domain
│
├── ContentManager.Infrastructure
│
├── ContentManager.Contracts
│
├── ContentManager.Abstractions
│
├── ContentManager.SharedKernel
│
├── ContentManager.Modules.Content
│
├── ContentManager.Modules.Media
│
├── ContentManager.Modules.SEO
│
├── ContentManager.Modules.Publish
│
├── ContentManager.Modules.Auth
│
└── ContentManager.Modules.AI


tests/

├── ContentManager.UnitTests
│
├── ContentManager.IntegrationTests
│
└── ContentManager.TestCommon
```

---

# Dependency Flow

```text
Desktop
    ↓
Controllers
    ↓
Application
    ↓
Domain


Infrastructure
    ↓
Application
    ↓
Domain


Tests
    ↓
All Layers
```

Domain must never depend on any layer.

---

# Project Responsibilities

---

## ContentManager.Desktop

Contains:

```text
Views
ViewModels
Navigation
Shell
Regions
```

Purpose:

User Interface only.

Forbidden:

- Business Logic
- Database Access
- Infrastructure Calls

---

## ContentManager.UI

Reusable UI Framework.

Contains:

```text
Themes

Styles

Controls

Icons

Templates

Behaviors

Dialogs
```

Purpose:

Provide consistent UI across all screens.

Reusable in future projects.

---

## ContentManager.Controllers

Application Facade Layer.

Acts as:

```text
ViewModel
    ↓
Controller
    ↓
Application Service
```

Contains:

```text
ArticleController

CategoryController

MediaController

PublishController

SeoController

AiWriterController
```

Responsible for:

- Use Case Execution
- Workflow Coordination
- DTO Mapping
- Validation Coordination

Forbidden:

- EF Core
- SQL
- View Logic

---

## ContentManager.Application

Contains:

```text
Commands

Queries

Validators

Services

Interfaces
```

Responsible for:

Business Workflows

Application Rules

Use Cases

---

## ContentManager.Domain

Contains:

```text
Entities

Value Objects

Aggregates

Enums

Domain Events

Domain Services
```

Contains core business rules.

Allowed Dependencies:

None

---

## ContentManager.Infrastructure

Contains:

```text
Persistence

Repositories

D1

External Services

Logging

Storage Providers

AI Integrations
```

Responsible for:

External Technology Integration

---

## ContentManager.Contracts

Contains:

```text
Requests

Responses

DTOs

Paged Results
```

Contains transport models only.

No business logic.

---

## ContentManager.SharedKernel

Contains:

```text
BaseEntity

Result

PagedResult

Exceptions

Specifications

Extensions

Constants
```

Shared by all modules.

---

## ContentManager.Abstractions

Contains:

```text
IAIProvider

IPublishProvider

IStorageProvider

ICurrentUser

IDateTimeProvider

IFileSystem
```

Purpose:

Decouple infrastructure implementations.

---

# Module Structure

Each Module follows:

```text
Module

├── Domain
├── Application
├── Infrastructure
└── Contracts
```

---

# Modules

---

## Content

Contains:

```text
Articles
Pages
Categories
Tags
Comments
```

---

## Media

Contains:

```text
Images
Videos
Documents
Storage
```

---

## SEO

Contains:

```text
Metadata

Schema

Sitemap

Redirects

OpenGraph
```

---

## Publish

Contains:

```text
Draft

Approval

Scheduling

Publishing
```

---

## Auth

Contains:

```text
Users

Roles

Permissions

Sessions
```

---

## AI

Contains:

```text
Writer

Rewrite

Translate

Keyword Generation

Category Suggestions

Summarization
```

---

# Entity Standards

All entities inherit:

```csharp
BaseEntity
```

Example:

```csharp
public abstract class BaseEntity
{
    public Guid Id { get; set; }

    public bool IsDeleted { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}
```

---

# Soft Delete Policy

Hard Delete is forbidden.

Required:

```csharp
entity.IsDeleted = true;
entity.DeletedAt = DateTime.UtcNow;
```

Global Query Filter:

```csharp
builder.HasQueryFilter(x => !x.IsDeleted);
```

---

# Repository Rules

One Aggregate Root

One Repository

Example:

```csharp
IArticleRepository

ICategoryRepository

IMediaRepository
```

Repositories must return:

```csharp
DTO

View Models

Paged Results
```

Not EF tracking entities.

---

# Database Policy

Provider:

Cloudflare D1

Access:

EF Core

Architecture:

```text
Application
    ↓
Repository
    ↓
DbContext
```

Direct DbContext access from UI is forbidden.

---

# Controller Rules

Controllers never return Entities.

Allowed:

```csharp
Result<T>

PagedResult<T>

Dto
```

Forbidden:

```csharp
Article

Category

Media
```

Controllers must remain reusable.

Future projects should be able to consume the same controller library.

---

# MVVM Rules

Framework:

CommunityToolkit.Mvvm

Base:

```csharp
ObservableObject
```

Commands:

```csharp
RelayCommand

AsyncRelayCommand
```

Preferred:

Source Generator

Example:

```csharp
[ObservableProperty]
private string title;
```

---

# Dependency Injection

Registration:

```csharp
IServiceCollection
```

Startup:

```csharp
Host.CreateDefaultBuilder()
```

No Service Locator Pattern.

Forbidden:

```csharp
ServiceProvider.GetService()
```

inside business logic.

---

# Logging

Provider:

Serilog

Minimum Levels:

```text
Information

Warning

Error

Fatal
```

Storage:

```text
Logs/
```

Daily rolling file logging required.

---

# AI Provider Architecture

All AI services implement:

```csharp
IAIProvider
```

Examples:

```csharp
OpenAIProvider

ClaudeProvider

GeminiProvider

DeepSeekProvider
```

UI must not depend on a specific AI provider.

---

# Publish Provider Architecture

All publishing services implement:

```csharp
IPublishProvider
```

Examples:

```csharp
WordPressProvider

GhostProvider

NuxtProvider

StaticSiteProvider
```

---

# UI Architecture

All screens must respect:

```text
Header

Toolbar

Filter

Content
```

No exceptions.

---

# Main Shell

```text
HeaderRegion

SidebarRegion

TabRegion

ContentRegion

FlyoutRegion
```

---

# Standard Screen Layout

```text
Page Header

Toolbar

Search & Filters

Main Content

Pagination
```

---

# Mandatory Reusable Controls

Implemented in:

```text
ContentManager.UI
```

Required:

```text
PageHeader

SearchBox

PrimaryButton

SecondaryButton

DangerButton

Card

TabHost

DataGrid

EmptyState

LoadingOverlay

NotificationHost
```

---

# Naming Conventions

Interfaces

```text
IArticleRepository
IContentService
```

Controllers

```text
ArticleController
PublishController
```

Views

```text
ArticleListView
ArticleEditorView
```

ViewModels

```text
ArticleListViewModel
ArticleEditorViewModel
```

---

# Testing Strategy

Testing is mandatory.

Feature is incomplete without tests.

---

## Unit Tests

Project:

```text
ContentManager.UnitTests
```

Coverage:

```text
80%+
```

Test:

- Domain
- Application
- Controllers

---

## Integration Tests

Project:

```text
ContentManager.IntegrationTests
```

Test:

- Repositories
- D1
- Infrastructure
- Storage
- Providers

---

## Test Common

Project:

```text
ContentManager.TestCommon
```

Contains:

```text
Builders

Fixtures

Seed Data

Mock Providers

Helpers
```

---

# Definition Of Done

A feature is complete only when:

✅ Entity

✅ Repository

✅ Service

✅ Controller

✅ DTO

✅ Validation

✅ Logging

✅ Unit Test

✅ Integration Test

✅ UI Screen

exist together.

---

# Forbidden Practices

❌ Business Logic in ViewModel

❌ Database Access in UI

❌ EF Core in Controller

❌ Hard Delete

❌ Static Global Services

❌ Circular References

❌ Service Locator

❌ Massive God Classes

❌ Direct Provider Usage from UI

❌ Duplicate UI Patterns

---

# Golden Rule

UI is replaceable.
Database is replaceable.
AI Provider is replaceable.
Publishing Provider is replaceable.
Infrastructure is replaceable.
Business Rules are not replaceable.
Protect the Domain at all costs.
Don't auto run unit test.
Don't auto build release.

---

# Memory Layer

## Purpose

The `ContentManager.Memory` layer provides centralized in-memory storage for:

- Runtime state management
- Application cache
- UI state tracking
- AI context management
- Event communication

It reduces unnecessary database access, improves UI responsiveness, and supports
AI workflows, multi-tab workspaces, multi-website management, and runtime
application state.

## Project Structure

```text
ContentManager.Memory/
├── Cache/
├── Session/
├── State/
├── Store/
├── Events/
├── Registry/
└── Extensions/
```

## Responsibilities

The Memory Layer is responsible for:

- Runtime state
- Application cache
- Current session
- Event publishing
- UI state
- Workspace state
- AI context
- Temporary data storage

The Memory Layer is **not** responsible for:

- Permanent storage
- Database access
- Business logic
- Domain logic
- Entity persistence

## Architecture Flow

```text
ViewModel
    ↓
Controller
    ↓
Application
    ↓
Memory Layer
    ↓
Repository
    ↓
Database
```

Memory acts as the first data source for runtime reads. The database remains
the source of truth.

## Components

### Cache

Cache repeatable lookup data, including:

- Categories
- Tags
- Roles
- Permissions
- Settings
- Websites

Benefits include faster screen loading and fewer D1 queries and API calls.

### Session

The session stores the current user's runtime context:

- Current user
- Current website
- Current role
- Permissions
- Language
- Theme

Interface:

```csharp
public interface ICurrentSession
{
    Guid UserId { get; }

    string UserName { get; }

    Guid WebsiteId { get; }

    string CurrentRole { get; }
}
```

### State

UI state includes:

- Sidebar state
- Selected website
- Opened modules
- Last active screen
- Layout preferences

Interface and example:

```csharp
public class UiState
{
    public bool SidebarCollapsed { get; set; }

    public string Theme { get; set; }

    public string CurrentModule { get; set; }
}
```

```csharp
public interface IUiStateStore
{
    // Define state-store operations here.
}
```

### Store

The store keeps temporary, volatile runtime data, such as:

- Draft changes
- Wizard data
- Filters
- Current search
- Temporary settings

Store data may be cleared at any time.

Interface:

```csharp
public interface IMemoryStore
{
    // Define memory-store operations here.
}
```

### Events

Events communicate between independent modules, reducing coupling and avoiding
direct ViewModel references.

Interface and usage:

```csharp
public interface IEventBus
{
    // Define event publishing and subscription operations here.
}
```

```csharp
_eventBus.Publish(new ArticleCreatedEvent(...));

_eventBus.Subscribe<ArticleCreatedEvent>(...);
```

## Cache Layer

Cache implementation examples:

- `CategoryCache`
- `TagCache`
- `UserCache`
- `RoleCache`
- `WebsiteCache`

Interfaces:

- `ICategoryCache`
- `ITagCache`
- `IWebsiteCache`

### Cache Policy

Cache is allowed for:

- Categories
- Tags
- Settings
- Permissions
- Roles
- Websites
- Configuration

Do not cache:

- Article bodies
- Media files
- Large rich-text content
- Video data
- Binary files

### Cache Expiration

| Cache type | Default lifetime |
| --- | --- |
| General cache | 10 minutes |
| Configuration cache | 60 minutes |
| Session cache | Application lifetime |

Support manual refresh through an operation such as:

```csharp
RefreshAsync()
```

## AI Workspace State

AI operations require conversational memory. Store:

- Prompt history
- Generated content
- AI suggestions
- Current context
- Selected model

Interface:

```csharp
public interface IAiWorkspaceStore
{
    // Define AI workspace operations here.
}
```

Example:

```csharp
public class AiWorkspaceState
{
    public string CurrentPrompt { get; set; }

    public string LastResponse { get; set; }

    public string SelectedProvider { get; set; }
}
```

## Multi-Website State

Store the currently selected website to support switching between managed
websites.

Interface:

```csharp
public interface IWebsiteContext
{
    Guid CurrentWebsiteId { get; }

    string CurrentWebsiteName { get; }
}
```

## Tab Workspace State

Desktop UI workspaces must store:

- Opened tabs
- Active tab
- Tab history
- Pinned tabs

Interface and example:

```csharp
public interface ITabWorkspaceStore
{
    // Define tab workspace operations here.
}
```

```csharp
public class WorkspaceState
{
    public List<TabInfo> OpenTabs { get; set; }

    public string ActiveTabId { get; set; }
}
```

## Search State

Search state stores:

- Last search
- Recent searches
- Current filters
- Sort order

Interface:

```csharp
public interface ISearchStateStore
{
    // Define search-state operations here.
}
```

## Notification State

Notification state supports:

- Success
- Warning
- Error
- Information

Interface:

```csharp
public interface INotificationState
{
    // Define notification-state operations here.
}
```

## Event Bus Rules

Prefer event-based communication between modules:

```text
Module A
    ↓
Event
    ↓
Module B
```

Avoid direct module references:

```text
Module A
    ↓
Direct Reference
    ↓
Module B
```

## Service Lifetimes

| Lifetime | Services |
| --- | --- |
| Singleton | Cache, memory store, session, event bus, and state stores |
| Scoped | Repositories and services |
| Transient | ViewModels, commands, and DTO builders |

## Logout Policy

On logout:

1. Clear the session.
2. Clear the cache.
3. Clear the workspace.
4. Clear AI context.
5. Clear search state.

Provide a `Reset()` operation for this cleanup.

## Startup Policy

Application startup sequence:

```text
Load Configuration
    ↓
Load Session
    ↓
Load Cache
    ↓
Load Website Context
    ↓
Restore Workspace
    ↓
Show UI
```

## Performance Rules

Cache lookups must be **O(1)**. Prefer:

```csharp
Dictionary<TKey, TValue>

ConcurrentDictionary<TKey, TValue>
```

Avoid searching large in-memory lists.

## Thread Safety

All shared memory services must be thread-safe. Prefer
`ConcurrentDictionary<TKey, TValue>` or use `ReaderWriterLockSlim` for more
complex scenarios.

## Monitoring

Expose memory statistics for:

- Cache entries
- Hit count
- Miss count
- Memory consumption
- Expiration count

Interface:

```csharp
public interface IMemoryStatistics
{
    // Define memory-statistics operations here.
}
```

## Definition of Done

Features that require runtime state must include:

- Memory store
- Cache strategy
- Cleanup strategy
- Unit tests
- Logging

## Golden Rule

> The database is the source of truth. Memory is the source of speed.
> Never store critical business data only in memory.

