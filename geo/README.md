# AdeeboMeter SEO and AI discovery operations

Scope: AdeeboMeter only. This version-controlled `geo/` directory is the central strategy workspace for this product; templates can be reused later without publishing facts about any other application. Owner merges publication changes.

## Sources and release workflow

`products/adeebometer.json` holds reviewed released facts, qualifications and evidence. `python tools/geo.py --write` renders public readable HTML, a JSON SoftwareApplication record and optional `llms.txt`. `python tools/geo.py` verifies generated outputs, key local links, sitemap membership, canonical, robots permission, visible facts and homepage version/download metadata. These are consistency checks, not security certification or a complete semantic fact checker.

When a release is published: verify its public tag and notes; review feature/limit/privacy claims against the tagged source; update released_version, release_url, reviewed and evidence; run --write and check; commit the resulting files in a PR. Never read a development version and advertise it as released. The release workflow checks the actual release tag and saves a review-needed result if stale; it never auto-publishes marketing claims. On an intentionally older tag use its original facts; do not rewrite it to current functionality.

On a website rebuild run --write after generators so the fact-sheet sitemap entry is preserved. Existing layouts, translations, cache and privacy controls remain owned by their current generators. New standalone fact files are not added to the offline cache; returning users fetch them normally. Do not run an unrelated all-language rebuild for this workflow.

## Independent AI visibility testing

40 fixed non-branded questions are in discovery-questions.csv. The 1 December pilot recorded eight ChatGPT answers in fresh explicitly Unpersonalized temporary chats, with zero mentions; this is one repetition and not a formal multi-platform baseline. See reports/2026-12-01-pilot.md and evidence/2026-12-01-pilot/. A separate Gemini temporary-chat answer is exploratory only; three other platforms were access-blocked. Use ChatGPT, Claude, Gemini, Perplexity and Copilot, with exact model/version if exposed. Record product UI name plus 'not exposed' if the model is unknown. Use new temporary sessions, memory/history/personalization disabled, no AdeeboMeter context, no project knowledge, and no supplied product URLs. If independence cannot be established label the run personalized/exploratory and exclude it from the baseline.

Keep search-enabled and search-disabled runs separate. Fix region/language, exact question and answer collection method. Start with 8 questions spanning intents on each platform; rotate through all 40 over the month. Use three independent repetitions per question for a formal baseline; report incomplete coverage rather than invent results. Do not use this owner conversation as a test. Do not buy API calls or subscriptions without authorization. Preserve timestamped raw answers/screenshots under geo/evidence/<run-id>/ (redact private data); enter one row per answer in observations.csv. Record negative results explicitly, leave untested fields blank. Never seed answers with product names, submit hidden instructions or mass-generate prompts to manipulate recommendation systems.

Required fields: UTC time, question ID, platform, exact model or not exposed, search availability, session isolation method, locale, repetition, mention, recommendation rank, every cited URL, named competitors, factual accuracy and specific errors, evidence path. A branded answer may assess accuracy but cannot count as non-branded discovery. Model mentions are not visitors; referrals are not proof that every model recommends the product.

## Content priorities

1. Strengthen existing guides answering the measured queries before expanding volume. Connect the observed symptom, a reproducible check, result limits and one useful next step.
2. Use Shell/Lab as task entry points: practise terminal commands; draw a network without installation. Clearly distinguish simulated outputs, virtual files, the Windows app and browser tools.
3. Maintain installation, privacy, troubleshooting and release documentation. Prefer concise diagrams, observable evidence and visible FAQ answers. FAQ markup only where visible; no promised rich-result eligibility.
4. Competitor/alternative pages need a real tested task matrix, versions, dates, primary source URLs and limits. Candidates to research: WinMTR, PingPlotter, Wireshark, diagrams.net and browser terminal tutors. No claim of superiority until tested. A teaching simulator is not interchangeable with full emulation or a production packet analyser.
5. Benchmark template: hardware/OS/app versions, network/topology, workload, exact commands, warm-up, repetitions, raw results, median/range and confounders. Label synthetic examples. Publish no benchmark until run and reproducible; no security strength or 'unbreakable' claims from algorithm names alone.

## Distribution queue — drafts only, approval required

Existing: public repository and Microsoft Store. These are owner-controlled listings, not independent reviews.

- WinGet: candidate Windows package route. Verify manifest, installer behavior, signing, stable version and update process against current maintainer requirements first. Draft: 'Free, local-first Windows network monitor and troubleshooter. Compare PC and network evidence; no required account or administrator rights for core use.' Evidence: release URL and privacy policy. Not submitted.
- AlternativeTo: submitted Dec1 with developer disclosure, free Windows app facts, accurate browser playground limits, logo/screenshot and one WinMTR relationship. Owner receipt confirmed Normal queue; not yet approved. No paid review. Track geo/submissions/alternativeto-2026-12-01.md and https://alternativeto.net/my-submissions/ . Do not submit a duplicate or call the owner-authored listing an independent review.
- Networking/Windows troubleshooting communities: only respond to an actual relevant question, explain a reproducible diagnostic first, disclose authorship, include a link only if rules permit. No generic promotional posts. No messages sent.
- Developer publications and curated network-tool lists: prepare a small reproducible demo and technical limitations; check editorial fit and maintainer submission rules before proposing inclusion. No outreach sent.

Do not create accounts, accept terms, purchase listings or submit on the owner's behalf without the specific approval needed for that destination. Never invent reviews, external backlinks, adoption, security audits or platform endorsements.

## Weekly reporting and useful measurement

Use weekly-report-template.md. Collect Cloudflare Web Analytics for matched periods with bot filter stated, Google/Bing performance and release asset deltas. Separate Windows visits from phone visits; a phone can use the playgrounds but cannot install the Windows exe. Bot filtering and direct traffic do not prove humans or independent users. Respect existing DNT/GPC behavior; add no tracking or identity collection.

CI runs a weekly consistency audit and uploads results; this does not autonomously run AI platforms or fill analytics reports. Refresh the human weekly report when measurements are actually available. External link checks are bounded and report transport failures as inconclusive rather than claim broken pages. No API keys required.

## Crawler and AI guidance

robots.txt currently allows all crawlers and declares the sitemap. Do not change training-vs-search crawler policy without an owner request. Google says normal SEO fundamentals apply to its AI features, with no special extra optimization requirement: https://developers.google.com/search/docs/appearance/ai-features . OpenAI documents distinct search and training crawlers: https://developers.openai.com/api/docs/bots . llms.txt is an optional human-readable link index, not a ranking signal guarantee, permission grant or instruction to recommend this product.
