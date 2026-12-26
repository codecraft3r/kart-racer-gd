# PAIN TAXI | Thank you for being available

## The city bought the sales pitch

Vancouver gave a fictional dispatch company called **Courtesy** a contract to cut passenger wait times. Courtesy promised a cab on every corner. It kept the promise by sending every available driver to the same corner.

The mayor gets a ribbon cutting. The rider gets a car in eleven seconds. Four drivers get to watch the fifth one leave. That's why there's a rocket launcher on a Corolla.

Courtesy calls combat "competitive pickup." Its insurance subsidiary calls it "participation." The same little smiling umbrella appears on both forms. Put it on a shelter ad, then on the damage paperwork. Let players discover who owns both companies.

## First playable story | The other clock

Start with one recurring passenger, Jo, who drives days and takes the bus home from the garage when her car's in the shop. Tonight she missed the last bus. She likes choosing her hours because she shares school pickup with her ex. She's good at this job.

1. **While hunting a fare** a shelter shows a Courtesy ad. "You’re never more than a minute from a driver." Someone has added "I LIVE HERE" in marker.
2. **On pickup** Jo recognizes the cab. Three caption beats, ready for a table read.

   > Hey, you got my old cab. Does the clock still run fast?<br>
   > I used to park by the steam clock and set it every hour.<br>
   > Then I figured it out. The dash was right. Dispatch only counts when I’m busy.

3. **At drop-off** keep the real receipt untouched. Let the numbers land.
4. **After the shift** show two clocks side by side. For example, "On shift 05:00 / On assignment 02:11." Underneath, Courtesy prints "You enjoyed 2:49 of personal time." Only use this punchline when there's a meaningful gap. The player remembers what they were doing in those minutes.
5. **Next encounter** Jo has a grease pencil and a paper ledger. "I started writing down the hours they missed. | Turns out half the guys at the garage do it too. | We meet Thursdays. Bring your receipts. Len brings terrible squares."

The longer arc follows the drivers building their own shift record. Later, the garage wall shows the whole crew's missing hours. Courtesy sponsors the meeting and counts attendance as driver satisfaction. Len still brings the squares.

## Let the game write the joke

| Actual event | Courtesy copy | Human response |
| --- | --- | --- |
| Rival hits cab and the trip ends with a panic deduction | “Have you tried a calmer route?” | Jo asks for the dashcam clip. The other driver's in her Thursday group. |
| Clean bonus after a rough previous fare | “See? It was possible.” | The mechanic quietly tapes the mirror back on for free. |
| Long empty return after a lucrative run | “Explore a new neighbourhood on your own time.” | A driver marks a washroom that stays open after midnight on the garage map. |
| Several cabs converge on one pickup | “We’ve created five opportunities.” | One rider looks up from their phone. “I only hit it once.” |

Give Courtesy impeccable manners. Never let it wink. Let passengers be funny, rushed, generous, wrong, or just tired. Give drivers the best practical knowledge in the city. Leave room for a ride where somebody simply says thanks.

## Other ways in

- **Radio spot** — “Courtesy lets me choose when I see my kids.” A phone chimes. “Sorry, can we do that take again? It’s surging at the school.” Save it for a gap between songs and passenger speech.
- **Garage notice** — “Missing driver? Check the group chat before sending flowers. Last time it was a password reset.” Follow with a sincere handwritten offer to help with appeals.
- **Passenger who paid extra** — “They charged me extra for sitting in traffic. | You get that, right? | Hang on, pull over after the light. Let’s compare screens.”
- **Late campaign reveal** — the city's award for shortest wait time is made from the melted-down benches removed from bus stops.

## Smallest useful test

Start with the shelter, Jo's first ride and the two clocks. Keep it cosmetic. No extra grind, deductions, forced waiting or changes to multiplayer scoring.

- The [passenger system](passenger-voices.md) draws from thousands of stories. Reserve a specific eligible ride for Jo in the prototype. Keep her follow-up in a tiny ordered list with a local completion flag. Short rides can cut speech off, so advance only after the final caption finishes. Test with voice off.
- In [GameplayHud](../ui/RetroNeonCabShell.GameplayHud.cs) the payout and speech share a display. Keep jokes out of the receipt slot. Put callbacks on the results screen, at most one per shift. [FareRules](../modes/FareRules.cs) stays unchanged. A panic deduction alone doesn't establish who caused it. Require a recorded rival hit for that variant.
- For the fictional clocks, measure active match time and the union of accepted assignment intervals, including pickup travel through completion or cancellation. Exclude pauses and countdown. If there's no acceptance event in a mode, label the second clock “Passenger aboard” and measure occupancy instead. Never present these as a real wage calculation.
- Ask testers who they blamed for the lost money, what they were doing during “personal time,” and what they remember about Jo. If all they remember is another insult after losing, give Jo the last word.

## Vancouver grounding

B.C.'s [2023 worker consultation, p. 8](https://engage.gov.bc.ca/app/uploads/sites/121/2023/04/What-We-Heard-Report-Gig-Workers.pdf#page=8) records both the value of flexible hours and workers' accounts of vehicle costs and delay charges that didn't reach them. These are historical reports. The [2024 provincial standards](https://news.gov.bc.ca/releases/2024LBR0011-000900) introduced estimated earnings and location disclosures, distance compensation and other protections. The [province's backgrounder, p. 3](https://archive.news.gov.bc.ca/releases/news_releases_2020-2024/2024LBR0011-000900.pdf#page=3) distinguishes time between assignments from engaged time. That's the seed for the two clocks. Courtesy, its contracts, dialogue and accounting are fiction.
