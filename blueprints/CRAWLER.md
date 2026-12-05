# CRAWLER.md

Version: 1.0

Module: Crawler
Create new project class wpf module in solution with name:ContentManager.Crawler. Put project into src folder

Purpose:

Discover, analyze and persist all URLs belonging to a website.

The crawler must:

- Discover URLs recursively
- Ignore sitemap.xml
- Ignore JavaScript rendering
- Work with raw HTML responses
- Build a complete site structure
- Store crawl results in database
- Detect SEO issues
- Build internal link graph

Inspired by:

- Screaming Frog SEO Spider
- Sitebulb
- Ahrefs Site Audit
- SEMrush Site Audit

---

# Goals

The crawler should:

✅ Find all reachable URLs

✅ Build page hierarchy

✅ Discover internal links

✅ Collect basic SEO metadata

✅ Detect SEO issues

✅ Save results into the database

✅ Support future re-crawling

---

# Non Goals

Not supported initially:

❌ Playwright

❌ Puppeteer

❌ Selenium

❌ JavaScript Rendering

❌ Sitemap Parsing

❌ External Website Crawl

---

# Architecture

```text
Website

     ↓

Crawler Engine

     ↓

Url Discovery

     ↓

Html Parser

     ↓

Metadata Parser

     ↓

Issue Detector

     ↓

Database
```

---

# Crawl Strategy

Strategy:

Breadth First Search (BFS)

Reason:

- Easy to monitor
- Easy to resume
- Better progress tracking
- Better UI feedback

---

# Crawl Flow

```text
Seed URL

     ↓

Download HTML

     ↓

Extract Links

     ↓

Normalize Links

     ↓

Filter Links

     ↓

Store Queue

     ↓

Visit Next URL

     ↓

No New URL

     ↓

Complete
```

---

# URL Discovery Rules

Allowed:

```html
<a href="">
```

Also Parse:

```html
<link rel="canonical">

<link rel="alternate">

<link rel="prev">

<link rel="next">
```

---

Ignored:

```html
<script>

<style>

iframe

javascript:
```

---

# Internal Link Rules

Allowed:

```text
https://website.com/page-a

https://website.com/page-b
```

---

Ignored:

```text
facebook.com

youtube.com

linkedin.com

twitter.com
```

unless explicitly enabled.

---

# URL Normalization

Convert:

```text
https://example.com/

https://example.com

https://example.com#section
```

into:

```text
https://example.com
```

---

Remove:

```text
Fragments

Tracking Parameters

UTM Parameters
```

Example:

```text
?page=1&utm_source=test
```

becomes:

```text
?page=1
```

---

# Crawl Rules

Maximum depth:

```text
Configurable
```

Default:

```text
10
```

---

Maximum URLs:

```text
Configurable
```

Default:

```text
100,000
```

---

Concurrent Requests:

```text
Configurable
```

Default:

```text
5
```

---

Request Timeout:

```text
30 seconds
```

---

# Database Schema

---

# CRAWL_JOBS

Purpose:

Represents one crawler execution.

Fields:

```text
Id

WebsiteId

Name

RootUrl

Status

StartedAt

CompletedAt

TotalUrls

ErrorCount
```

---

Status Values

```text
Pending

Running

Paused

Completed

Failed

Cancelled
```

---

# CRAWL_URLS

Purpose:

Stores all discovered pages.

Fields:

```text
Id

JobId

ParentUrlId

Url

Path

Depth

StatusCode

ContentType

Title

MetaDescription

CanonicalUrl

H1

IsVisited

DiscoveredAt

LastCrawledAt
```

---

Example

```text
https://site.com

https://site.com/about

https://site.com/blog

https://site.com/blog/post-a
```

---

# CRAWL_LINKS

Purpose:

Stores relationship between pages.

Fields:

```text
Id

SourceUrlId

TargetUrlId

AnchorText

CreatedAt
```

---

Example

```text
Page A

links to

Page B
```

---

# CRAWL_ISSUES

Purpose:

Stores SEO and crawl problems.

Fields:

```text
Id

UrlId

IssueType

Severity

Message

CreatedAt
```

---

Severity

```text
Info

Warning

Critical
```

---

Issue Types

```text
404

500

MissingTitle

MissingDescription

DuplicateTitle

DuplicateDescription

MultipleH1

MissingCanonical

RedirectLoop

RedirectChain
```

---

# Future Table

# CRAWL_SNAPSHOTS

Purpose:

Compare site changes over time.

Fields:

```text
Id

WebsiteId

CreatedAt

TotalUrls
```

---

# Domain Model

---

# CrawlJob

Represents a crawl session.

```csharp
CrawlJob
```

---

# CrawlUrl

Represents a discovered URL.

```csharp
CrawlUrl
```

---

# CrawlLink

Represents an internal link.

```csharp
CrawlLink
```

---

# CrawlIssue

Represents an SEO issue.

```csharp
CrawlIssue
```

---

# Service Architecture

---

# ICrawlerEngine

Responsibilities:

```text
Manage Crawl Process

Queue URLs

Track Progress
```

---

# IUrlDiscoveryService

Responsibilities:

```text
Extract Hyperlinks

Normalize URLs

Filter Links
```

---

# IHtmlFetchService

Responsibilities:

```text
Make HTTP Requests

Download HTML

Handle Redirects
```

---

# IMetadataParser

Responsibilities:

Extract:

```text
Title

Meta Description

Canonical

H1
```

---

# IIssueDetector

Responsibilities:

Detect:

```text
SEO Issues

Broken Links

Duplicate Metadata
```

---

# Runtime Components

---

# Crawl Queue

Purpose:

Store pending URLs.

Implementation:

```text
ConcurrentQueue
```

---

# Visited URLs

Purpose:

Prevent duplicate crawling.

Implementation:

```text
HashSet
```

---

# Crawl Statistics

Track:

```text
Total URLs

Visited URLs

Pending URLs

Failed URLs

Elapsed Time
```

---

# UI Screens

---

# CrawlDashboard

Displays:

```text
Active Jobs

Completed Jobs

Statistics
```

---

# CrawlJobView

Displays:

```text
Current Progress

Queue Size

Visited Count

Errors
```

---

# UrlExplorerView

Displays:

```text
Website Tree

URL List

Status Codes

Metadata
```

---

# IssueExplorerView

Displays:

```text
SEO Issues

Broken Links

Warnings

Errors
```

---

# Recommended Layout

```text
Crawler

├ Dashboard

├ Jobs

├ URLs

├ Internal Links

├ Issues

└ Statistics
```

---

# Database Indexes

Required Indexes

CRAWL_URLS

```text
Url

JobId

StatusCode

ParentUrlId
```

---

CRAWL_LINKS

```text
SourceUrlId

TargetUrlId
```

---

CRAWL_ISSUES

```text
UrlId

IssueType
```

---

# Performance Rules

Always use:

```text
HashSet
```

for visited URLs.

---

Never use:

```text
List.Contains()
```

for URL existence checking.

---

Save URLs in batches.

Recommended:

```text
100

250

500
```

records per batch.

---

# Abort Rules

Crawler must stop when:

```text
Maximum URL Count reached

Maximum Depth reached

User Cancels

Website Unreachable
```

---

# Definition Of Done

Crawler feature is complete when:

✅ Crawl Job Created

✅ URL Discovery Working

✅ Queue Management Working

✅ SEO Metadata Extraction Working

✅ Internal Links Persisted

✅ Issues Persisted

✅ Database Updated

✅ UI Progress Displayed

✅ Unit Tests

✅ Integration Tests

exist together.

---

# Golden Rules

Rule 1

Never crawl the same normalized URL twice.

Rule 2

Only crawl internal URLs.

Rule 3

Database is the source of crawl history.

Rule 4

Queue drives the crawler.

Rule 5

All discovered URLs must be persisted.

Rule 6

Crawler must be resumable.

Rule 7

No JavaScript rendering in Version 1.

Final Principle:

Discover.
Analyze.
Persist.
Repeat.

# Scheduling and Startup Policy

- Manual crawls start only after the user clicks a crawl action.
- Scheduling is disabled by default and must be explicitly enabled and saved.
- Enabled schedules run only while the application is open.
- An overdue schedule is advanced on startup instead of starting an unexpected crawl.

Sprints:
Sprint 1
✅ Crawl Engine
✅ Url Discovery
✅ Database

Sprint 2
✅ Metadata Parser
✅ Link Graph

Sprint 3
✅ Issue Detection
✅ Dashboard

Sprint 4
✅ Snapshot Compare
✅ Crawl Scheduler
✅ Multi Website Crawl