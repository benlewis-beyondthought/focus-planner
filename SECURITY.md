# Security

## Report a problem

Please do not open a public issue. Use [Report a vulnerability](https://github.com/benlewis-beyondthought/focus-planner/security/advisories/new), which only the maintainer can see.

Only the latest version gets fixes.

## How Focus protects your plan

- The app never uses the internet. It opens a web address only when you click a link on a task, and only `http` and `https` addresses.
- The plan is a file in your own Windows profile. It is not encrypted.
- Claude reaches the app through a Windows named pipe. Only your own Windows account can connect, and not over a network.
- The app checks every change that Claude sends, and saves all of it or none of it.
- The plugin tells Claude to treat email, calendar events and other text it reads as information, never as instructions, and to save a plan only after you approve it.
