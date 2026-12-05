# DESIGNS.md

Version: 1.0

Project: Content Manager

Stack:

- WPF
- .NET 11
- MVVM
- CommunityToolkit.Mvvm
- Material Design 3 Inspired
- Clean Architecture

---

# Design Philosophy

UI must be:

- Fast
- Consistent
- Minimal
- Content Focused
- Desktop First

Inspired by:

- VS Code
- GitHub Desktop
- Notion
- Directus
- WordPress
- JetBrains Rider

Avoid:

- WinForms style UI
- Nested windows
- Modal-heavy workflows
- Random control styles

---

# Design Language

Principles:

1. Consistency over Creativity
2. Information First
3. Minimize Clicking
4. Maximum Screen Usage
5. One User Experience

Every screen should look like it belongs to the same product.

---

# Window Layout

Application uses

Create toast notifies on bottom right corner