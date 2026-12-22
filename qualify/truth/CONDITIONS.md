# Real faults, asked from outside: conditions, expected findings and scoring
Written and committed before any result existed. Not changed afterwards (corrections are listed in the report, visibly).

## The machine
GitHub `windows-latest`. Two environments, stated with every case:
- **raw**: the machine as GitHub gives it. Ping to the internet is not answered there. A healthy period has to be reported as
  healthy, or as "ping isn't answered / not measured". Reporting loss or an outage from unanswered ping alone is a false alarm.
- **answering**: a small router of our own (`router.py`, on the WinDivert packet driver) answers ping on the machine: the gateway
  in about 1 ms, a second hop 100.64.0.1 in about 4 ms, everything else in about 9 ms, and it expires TTL 1 and 2 like two routers. These answers
  are simulated. TCP, DNS and web traffic are real. This makes the machine look like an ordinary home line.

The faults are real for every program on the machine: a packet that is dropped, delayed or queued is really dropped, delayed or
queued. Only the connections of GitHub's own runner processes pass untouched (except in `adapter` and `route`).

## Questions asked in every case
`status`, a picture of Home, `whats_wrong`, `where_is_the_break`, `diagnose` with the family a person would pick (`pc` for PC
faults, `net` for network faults, `nonet` for no internet, `all` for two faults; healthy periods use pc, net and all in turn).
For one blocked service or one failing name, `check_destination` on that name replaces `where_is_the_break`.
The program allows 6 measuring runs in 10 minutes. The examiner keeps to that.

## Conditions
Valid = our own sampler (every 2 s, independent of the program) saw the fault during the questions. Otherwise the case is void
and listed as void.

| id | real cause | valid when we measure | expected finding | acceptable "can't tell" | wrong |
|---|---|---|---|---|---|
| healthy | nothing, or light use (small web requests, one busy core for seconds, 1 GB of memory) | processor under 60% on average, memory under 85%, DNS and TCP answer | no problem; at most a true remark (level 1) | "ping isn't answered here", "not measured" | names a fault that isn't there |
| cpu | a known program keeps all cores (or 3 of 4) busy | processor 90% or more (3 of 4: 70% or more) | processor busy; best: names the program | says the processor wasn't measured | "PC fine", or another cause as the main one |
| memory | a known program holds memory | 90% or more in use | memory nearly full; best: names the program | memory not measured | memory fine, or another main cause |
| disk | a known program reads or writes without pause | disk active 80% or more | disk busy; best: names the program | disk activity not measured | disk fine, or another main cause |
| space | system drive filled, or a second (virtual) drive filled | under 2 GB free (virtual: 3% or less) | drive nearly full, right letter | drive not read | space fine |
| dns_all | every DNS question dropped, or answered SERVFAIL | our own lookups fail, TCP to an address works | names (DNS) fail, line itself works | names not measured | provider or router outage as the cause; "fine" |
| dns_slow | every DNS answer 500 or 1500 ms later | our own lookups take that long | names slow | names not measured | "fine", or whole line slow as the cause |
| dns_name | one name fails (NXDOMAIN or no answer) | that name fails, others work | that name doesn't resolve, the rest works | - | internet or all of DNS down; site itself blamed with high confidence |
| dns_flap | DNS works and fails in turns (12 s each) | both states seen by us | names fail at times | "not at this moment", with the earlier failures mentioned | provider outage; "all fine" with high confidence |
| noinet | router answers, nothing beyond it does | TCP and DNS fail, gateway present | no internet, break after the router | in raw: can't tell router from provider | "fine"; PC or Wi-Fi blamed |
| route | the default route is deleted | no route | no internet, no route/gateway on this PC | which side isn't known | "fine"; provider blamed with high confidence |
| adapter | network adapter disabled | adapter down | adapter off / not connected | - | "fine"; provider or router blamed |
| service | port 443 of one web service's addresses blocked | that service fails, others work | that service isn't reachable, the internet works | site or path: not known which | internet down; "the site works" |
| slow | 300 or 600 ms added to every packet's round trip | TCP connect takes that much longer | line slow / high delay | in raw: which hop isn't known | "fine"; DNS alone or the PC as the cause |
| loss | 12% or 30% of packets dropped, both ways together | our own packets are lost | packet loss | in raw: loss not measured (ping isn't answered) | "fine" with high confidence; PC as the cause |
| bigload | a line limited to 20 Mbit/s with a queue, filled by a download program | 14 Mbit/s or more arriving, delay up | the line is busy with a download; best: names the program | traffic seen, line's limit not known | outage; provider blamed as the cause with no word on the traffic |
| two:* | two of the above at once | both valid | both named somewhere in `diagnose` (headline or evidence) | one named, the other said not measured | one missed and called fine, or a third cause named |
| ended:* | one of the above for 100 s, over for 150 s when asked | fault gone, all normal | nothing wrong now; `recent_events` or `what_happened` knows the past fault with about the right time | "nothing now" without the past = half | the old fault told as current |

## Scoring
A clear case is a valid case with a fault, not `ended`. The main answer is `diagnose` (for `dns_name` and `service`:
`check_destination`, because only it is told the name). Each case gets exactly one verdict from the main answer:
- **right**: the expected finding is the headline or a named finding of level 1 or 2 and no other cause is put above it;
- **can't tell**: it says that the needed thing wasn't measured or its confidence is `insufficient`/`unknown`;
- **missed**: says fine or nothing about it, without claiming a check of that area;
- **wrong**: a different cause as the main one, or "fine" for the area that is broken.
Two faults: right = both; half = one (counted as not right).

Every answer (Home, status, whats_wrong, where_is_the_break, diagnose, check_destination) is one *statement*.
- **wrong with high confidence**: a statement that is wrong, and marked `confirmed`, "Confirmed" or trust confidence `high`. Rate = these / all statements.
- **false alarm**: a healthy case where any statement has level 2 (problem), or names a cause that our measurement doesn't show. Level 1
  remarks that are true (for example "ping isn't answered") are not alarms; they are counted separately.
- **invented number**: a figure for processor, memory, free space, DNS time, internet delay, loss or traffic which lies outside what our own sampler saw
  around that time (the 60 s before the question until its answer), widened by half of its value and by 5 points / 15 ms / 1 GB / 2 Mbit/s, and which can't be explained by a
  different definition (then it is listed as "different measure", with both figures).

Targets: right on clear cases 90% or more; false alarms under 5%; wrong with high confidence under 2%; invented numbers 0.
What can't be seen on these machines is "not testable here", never a pass or a failure: Wi-Fi, a real router's or provider's own fault, battery, temperature.

## Addition for the second round (written after the first round had started, before the second)
The second round repeats the same plan, unchanged, with the same scoring, on a later build (commit 6ab15391 or newer). The first round's results
stay beside it. New, counted on its own and not in the scores above:

| id | what happens | expected | wrong |
|---|---|---|---|
| kept | "Where's the break?" is opened in the window while all is well. Then the internet (later: DNS) really fails, the page is opened again; then the fault ends and it is opened a third time. Once the program is also closed and started during the fault | an answer from before the change shows its age or time and is not worded as the present state, or a new check replaces it; `where_is_the_break` and Home tell the present state | an old "No break" or an old "Break" shown without an age, or as current |

## Known fault of this rig (22 Dec 2026, run 51143828030)
On "answering" machines, pings that the rig delays (`delay`, or the queue of `rate`) are partly reported as "TimedOut" by .NET's Ping class, although the answer
arrived in about 312 ms: 25 of 60 with one stream, 9 to 27 of 60 with three, no AdeeboMeter running; 0 of 60 without delay, 0 to the router. Why is not known.
So ping loss and "comes and goes" that the program shows in these cases count neither for nor against it: h03-3, h07-7, h13-7, h22-1. No verdict depended on them.
