# Changelog

## [3.45.1](https://github.com/realgarit/phonedesk/compare/v3.45.0...v3.45.1) (2026-12-24)


### Bug Fixes

* replace the deprecated postflight block in the Homebrew cask ([f27ff99](https://github.com/realgarit/phonedesk/commit/f27ff99e59ee814449428e3661ae903cebcc058a))
* replace the deprecated postflight block in the Homebrew cask ([7dff335](https://github.com/realgarit/phonedesk/commit/7dff335451cdedd87e2e6398b90496389fb5b8f8))

## [3.45.0](https://github.com/realgarit/phonedesk/compare/v3.44.3...v3.45.0) (2026-12-21)


### Features

* caller ID policies, group members, external targets and queue announcements ([c737b6d](https://github.com/realgarit/phonedesk/commit/c737b6dab7525fb1cf51cfaccd7dd59d3a17520f))
* external phone targets, queue announcements and on-call health note ([7b5a945](https://github.com/realgarit/phonedesk/commit/7b5a94591535fc00a325acbe361769162b5071d0))
* group members and caller ID policies in both heads ([014d023](https://github.com/realgarit/phonedesk/commit/014d0237f2cfaceff5e0325572814b714afead44))


### Bug Fixes

* independent review findings for announcements, caller ID and members ([f48804b](https://github.com/realgarit/phonedesk/commit/f48804bb1e2969369c0acae209b3767e1728c252))
* review findings for targets, announcements, group members and caller ID ([e1485bd](https://github.com/realgarit/phonedesk/commit/e1485bd1f7a9b399b535df6aaa8185cbef3da017))

## [3.44.3](https://github.com/realgarit/phonedesk/compare/v3.44.2...v3.44.3) (2026-12-14)


### Bug Fixes

* stop locking processes in install dir during Windows upgrade ([d245253](https://github.com/realgarit/phonedesk/commit/d245253fb64aa8c7bdc38f3c3f17e8040cea581f))
* stop locking processes in install dir during Windows upgrade ([998d58a](https://github.com/realgarit/phonedesk/commit/998d58a3b5396bfdd57f11c53bc3fadc41256291))
* use WMI process lookup in installer and extract smoke script ([4c3bc63](https://github.com/realgarit/phonedesk/commit/4c3bc638a505cbe65130038611af32aa7e67ed4d))

## [3.44.2](https://github.com/realgarit/phonedesk/compare/v3.44.1...v3.44.2) (2026-12-14)


### Bug Fixes

* **deps:** bump bundled PowerShell module versions ([8732243](https://github.com/realgarit/phonedesk/commit/87322436494f6314381bb3b36e64551cc9e58b58))
* **deps:** bump bundled PowerShell module versions ([58dce28](https://github.com/realgarit/phonedesk/commit/58dce28ea9ccf6a3ca5d0cfd8d13810409479c01))
* prevent user-scope Graph module auto-load and bump PowerShell SDK to 7.6.11 ([624d162](https://github.com/realgarit/phonedesk/commit/624d1628795efc3a774bba59c9e5996ff8852ee3))
* prevent user-scope Graph module auto-load and bump PowerShell SDK to 7.6.11 ([ec59d34](https://github.com/realgarit/phonedesk/commit/ec59d349afca2032b6408b0eefc1de0d57e22e72))

## [3.44.1](https://github.com/realgarit/phonedesk/compare/v3.44.0...v3.44.1) (2026-12-05)


### Bug Fixes

* count the users of a call queue before Teams lists them as agents ([950e514](https://github.com/realgarit/phonedesk/commit/950e514f577103ba5f1aef11272fa7f10d74d099))
* faults found in a live tenant-to-tenant migration ([ba3618e](https://github.com/realgarit/phonedesk/commit/ba3618e88dcbb11751a763a2b091c272e2be37e5))
* faults found in a live tenant-to-tenant migration ([517e112](https://github.com/realgarit/phonedesk/commit/517e11240669231ef39222e460c2f8eefc9f1346))
* findings of the fourth review of the migration field fixes ([45f7ad6](https://github.com/realgarit/phonedesk/commit/45f7ad65a940bb2851c36012d21c09bea5ebdceb))
* findings of the second review of the migration field fixes ([94693d1](https://github.com/realgarit/phonedesk/commit/94693d165ab075010c00aa0104a9eff5c4e4d6ab))
* findings of the third review of the migration field fixes ([dd11b26](https://github.com/realgarit/phonedesk/commit/dd11b2621a6ff6b7c463e8e51ecc96422185b176))
* pass the PR number to the Semgrep comment step through the environment ([6e54d4c](https://github.com/realgarit/phonedesk/commit/6e54d4c63bf7c491120f9edd53f21fd991c491e8))

## [3.44.0](https://github.com/realgarit/phonedesk/compare/v3.43.2...v3.44.0) (2026-12-04)


### Features

* create a migration package in the target tenant ([43561f1](https://github.com/realgarit/phonedesk/commit/43561f121c22036d170bff9e4d720fa9c264651b))
* create a migration package in the target tenant ([f1c4d99](https://github.com/realgarit/phonedesk/commit/f1c4d996631ce098d7f842df09b4823669237e65))


### Bug Fixes

* a migration plan is bound only to the Phone System license ([926f607](https://github.com/realgarit/phonedesk/commit/926f607e9bd74be998df7b55940707bf6c39d3bb))
* cut what the review found redundant, and let a client find a long export ([1fbb7c4](https://github.com/realgarit/phonedesk/commit/1fbb7c4e4b67403b698c03f56e6c32a1ab7d39c9))
* cut what the review found redundant, and let a client find a long export ([4282ca8](https://github.com/realgarit/phonedesk/commit/4282ca8ebe22c423f15f97b9f57d82203cfbc3b5))
* migration import finds what an earlier run created by its ID ([db685b6](https://github.com/realgarit/phonedesk/commit/db685b6085249e3b100f4dc8282bbbd892abc3d2))
* migration import follow-ups of the review ([a1028fe](https://github.com/realgarit/phonedesk/commit/a1028fe4f5b1cdedf6a0345e746573af5526cca2))
* migration import keeps its record when it stops early ([2950af8](https://github.com/realgarit/phonedesk/commit/2950af833e3adb5e164daa6ab2d868db24aedbf7))
* migration import review findings ([#326](https://github.com/realgarit/phonedesk/issues/326)) ([e395040](https://github.com/realgarit/phonedesk/commit/e3950400558d12c6422f83883fb7410eaee9ee95))
* migration import review findings ([#326](https://github.com/realgarit/phonedesk/issues/326)) ([68d47e0](https://github.com/realgarit/phonedesk/commit/68d47e0b91199c1c7e271660b134c53804ce2460))
* migration import review of PR 327 ([4af1b45](https://github.com/realgarit/phonedesk/commit/4af1b45f631dea827ace9335fd54ac3e853ab30e))
* migration import uploads an audio file again when Teams deleted it ([b4ab618](https://github.com/realgarit/phonedesk/commit/b4ab6184d2bdde6cde8b5f1bc8ab237004ab6e7a))

## [3.43.2](https://github.com/realgarit/phonedesk/compare/v3.43.1...v3.43.2) (2026-12-04)


### Bug Fixes

* a migration package is complete or not written, and tenant names with brackets ([6f281f7](https://github.com/realgarit/phonedesk/commit/6f281f7bc44797d9bcdbc6233f75088465abc239))
* a migration package is complete or not written, and tenant names with brackets ([1e1bb3e](https://github.com/realgarit/phonedesk/commit/1e1bb3e03a7e274ec3e75bca88e17b237509c0fd))

## [3.43.1](https://github.com/realgarit/phonedesk/compare/v3.43.0...v3.43.1) (2026-12-04)


### Bug Fixes

* lock the greeting of a call queue whose greeting is an audio file ([bb00d5b](https://github.com/realgarit/phonedesk/commit/bb00d5bca285d3a913c4bbabfdbe0c8465770d5b))
* lock the greeting of a call queue whose greeting is an audio file ([f5bb0b9](https://github.com/realgarit/phonedesk/commit/f5bb0b97c5bd53025727cee378266325cc4c381c))

## [3.43.0](https://github.com/realgarit/phonedesk/compare/v3.42.0...v3.43.0) (2026-12-04)


### Features

* export a tenant as a migration package ([5fee66b](https://github.com/realgarit/phonedesk/commit/5fee66bf31493a3ed34c0bc86ef069ecedf7cb40))
* export a tenant as a migration package ([50bec79](https://github.com/realgarit/phonedesk/commit/50bec79fa06aeb3b574891e0711080b5292d53e2))
* read-only mode for the source tenant of a migration ([569b7a5](https://github.com/realgarit/phonedesk/commit/569b7a5737183000a24fea23e55ef084f19809b9))
* read-only mode for the source tenant of a migration ([c40aca5](https://github.com/realgarit/phonedesk/commit/c40aca5d716a945e485ec988a01a035ca7d3d199))


### Bug Fixes

* a profile uses only the sign-ins it made itself ([7a3ea3f](https://github.com/realgarit/phonedesk/commit/7a3ea3f1eb511de2344a1d0bb903da386ea2ecb7))
* a profile uses only the sign-ins it made itself ([46972fe](https://github.com/realgarit/phonedesk/commit/46972fe7a6629b40fa49d175fddd6815bbb3d6e1))
* read a migration package from the full path of its folder ([bfffe1b](https://github.com/realgarit/phonedesk/commit/bfffe1bfcc7c473af736dd81473f0ba075cfa7d2))

## [3.42.0](https://github.com/realgarit/phonedesk/compare/v3.41.3...v3.42.0) (2026-12-04)


### Features

* rename holiday schedules, name the menu of a copied holiday, and create schedules without the full backup ([a9ea0f5](https://github.com/realgarit/phonedesk/commit/a9ea0f5fdd4361d91541d4f9ae44411bcb6e7a86))
* rename holiday schedules, name the menu of a copied holiday, create schedules without the full backup ([c0de0df](https://github.com/realgarit/phonedesk/commit/c0de0df257a4d4716485a2a16cac348e0a46508d))


### Bug Fixes

* holiday rename gives the same names on a retry, and schedule creation finds the name the script wrote ([0cc5402](https://github.com/realgarit/phonedesk/commit/0cc5402967856e8c41980defbbd70ae38977f898))

## [3.41.3](https://github.com/realgarit/phonedesk/compare/v3.41.2...v3.41.3) (2026-11-27)


### Bug Fixes

* confirm an edit target given as a sign-in name, in both heads ([bccb843](https://github.com/realgarit/phonedesk/commit/bccb843812e47922406a6d3b5fddc306e91ecadd))
* confirm an edit target given as a sign-in name, in both heads ([fd45972](https://github.com/realgarit/phonedesk/commit/fd45972c83d71cac8392c8f8905e756404426bd6))

## [3.41.2](https://github.com/realgarit/phonedesk/compare/v3.41.1...v3.41.2) (2026-11-27)


### Bug Fixes

* **mcp:** session_status reports the release version ([03ca087](https://github.com/realgarit/phonedesk/commit/03ca087838f169bf5fff35a9d0f8d91e7ac45162))
* **mcp:** session_status reports the release version ([d3b8daa](https://github.com/realgarit/phonedesk/commit/d3b8daa3dc6fa3e62cb8f3d2296d80bd27209f93))

## [3.41.1](https://github.com/realgarit/phonedesk/compare/v3.41.0...v3.41.1) (2026-11-27)


### Bug Fixes

* working Auto Attendants page and per-day second time range ([4da7218](https://github.com/realgarit/phonedesk/commit/4da721898e9b4a75a5c051884c009261f90e9e4e))
* working Auto Attendants page and per-day second time range ([b00b2ba](https://github.com/realgarit/phonedesk/commit/b00b2baa0d1b34b84ca0d4e2dded62cf5d7cc14e))

## [3.41.0](https://github.com/realgarit/phonedesk/compare/v3.40.0...v3.41.0) (2026-11-27)


### Features

* both heads draw the call-flow pictures of the report ([c27b3e9](https://github.com/realgarit/phonedesk/commit/c27b3e955bbcda2b77d6904cc936b8a5a5d04a44))
* both heads draw the call-flow pictures of the report ([61d6b83](https://github.com/realgarit/phonedesk/commit/61d6b83520d5bd06b38fa68ef04ca7ea2f5e5076))


### Bug Fixes

* **deps:** bump bundled PowerShell module versions ([a32fae9](https://github.com/realgarit/phonedesk/commit/a32fae974faf210b11e9a373a79de5e92b968756))

## [3.40.0](https://github.com/realgarit/phonedesk/compare/v3.39.0...v3.40.0) (2026-11-27)


### Features

* change a call queue or an auto attendant that exists, in the app and the MCP server ([9c2262b](https://github.com/realgarit/phonedesk/commit/9c2262bb7301588f74f96a95774dfdc8fa459737))
* change a call queue or an auto attendant that exists, in the app and the MCP server ([d9c2a3c](https://github.com/realgarit/phonedesk/commit/d9c2a3cf03d0374a20f64a8081aaa3da45b365c4)), closes [#65](https://github.com/realgarit/phonedesk/issues/65)
* check the dry-run preview against the tenant, in the app and the MCP server ([48dc702](https://github.com/realgarit/phonedesk/commit/48dc7024d39c79440480f76a34fb36afad065d0e))
* check the dry-run preview against the tenant, in the app and the MCP server ([f354f3a](https://github.com/realgarit/phonedesk/commit/f354f3a6ff05a39de132df1c843fdfbc67e6629b)), closes [#139](https://github.com/realgarit/phonedesk/issues/139)
* customer profiles with one-step switching, in the app and the MCP server ([8bfec28](https://github.com/realgarit/phonedesk/commit/8bfec2879479f0b99b9a0134174e3ad0fb36c888))
* customer profiles with one-step switching, in the app and the MCP server ([cded454](https://github.com/realgarit/phonedesk/commit/cded4540603b0b881b6053a2d70ab8b803d81343)), closes [#70](https://github.com/realgarit/phonedesk/issues/70)
* one PowerShell session and Graph sign-in per profile, and give up a hanging Teams sign-in ([e5a4404](https://github.com/realgarit/phonedesk/commit/e5a44046a452a3b30d5692ef6230e670af73ed7b))
* one PowerShell session and Graph sign-in per profile, and give up a hanging Teams sign-in ([dc6fe0c](https://github.com/realgarit/phonedesk/commit/dc6fe0c0dafabecee24dbe58cec0317c56a18622)), closes [#70](https://github.com/realgarit/phonedesk/issues/70) [#271](https://github.com/realgarit/phonedesk/issues/271)
* public holidays of more countries and calendar file import, in the app and the MCP server ([9e1a275](https://github.com/realgarit/phonedesk/commit/9e1a2750311234776a2dd68ce57b3e906d254c17))
* public holidays of more countries and calendar file import, in the app and the MCP server ([dd9ce8c](https://github.com/realgarit/phonedesk/commit/dd9ce8c9ca53b00bbff0035c52058971bfb3c3a6)), closes [#75](https://github.com/realgarit/phonedesk/issues/75)
* readable tenant report as HTML, workbook and call-flow diagrams, in the app and the MCP server ([39c2ec7](https://github.com/realgarit/phonedesk/commit/39c2ec770809d6cd6e415588b4d030c7c90eb62c))
* readable tenant report as HTML, workbook and call-flow diagrams, in the app and the MCP server ([63126ed](https://github.com/realgarit/phonedesk/commit/63126ed1fe6f332d99f819779d17da6dfa6f66b8)), closes [#73](https://github.com/realgarit/phonedesk/issues/73)
* record every setup run, resume it and roll it back, in the app and the MCP server ([5412aea](https://github.com/realgarit/phonedesk/commit/5412aeaf0fed110ca05dd7fdda13ec982be0b758))
* record every setup run, resume it and roll it back, in the app and the MCP server ([a976faf](https://github.com/realgarit/phonedesk/commit/a976faf4136b61469e50ab194e970c02f49670c8)), closes [#69](https://github.com/realgarit/phonedesk/issues/69)


### Bug Fixes

* bind a change of opening hours to its schedule, and never call an unread save confirmed ([6bbc47d](https://github.com/realgarit/phonedesk/commit/6bbc47d0b47b52d5ca52a80c4fa4b5633a113246))
* bind a change to the session it was checked for, drop a given-up Teams result, one shared profile switch ([7986916](https://github.com/realgarit/phonedesk/commit/7986916e47ec546ca1d117b9a6d7a21d04211d18))
* fail the preview for a number Teams blocks or that a resource account cannot have ([7a39144](https://github.com/realgarit/phonedesk/commit/7a39144f1153a646e873a4bf0c9a367c3a1a67f5))
* fail the preview for a number Teams blocks or that a resource account cannot have ([e723c16](https://github.com/realgarit/phonedesk/commit/e723c16cd1bfe8a1538631d946322ba914bd9b53))
* give details of a shared name to no object, and always show overflow and timeout ([341bb8c](https://github.com/realgarit/phonedesk/commit/341bb8c72e95c098294dc1bf6074f1bff9476518))
* keep schedules in a rollback, reset the run after it, and stay in one tenant ([6b9a2fe](https://github.com/realgarit/phonedesk/commit/6b9a2fe99b9e4955e9871d87ee40535fd00b5855))
* read the length of a calendar event, choose the year before the limit, and guard file paths once ([b76d695](https://github.com/realgarit/phonedesk/commit/b76d6950bebc99a64b95ff5b6297132e435f7ba9))
* refuse network and device paths for files an AI client names ([b5c426f](https://github.com/realgarit/phonedesk/commit/b5c426fff06e0acf91d03c95014df4675dbc7ba6))
* restore the profile's tenant at MCP start, keep edits on a switch to the same profile, wait for open sign-ins ([27f4b72](https://github.com/realgarit/phonedesk/commit/27f4b72e98bebe7d2586894255c20183fdeca285))
* search the tenant for the names as the provisioning scripts write them ([77705b5](https://github.com/realgarit/phonedesk/commit/77705b57b1033e6d1f2ad032af7a86d084377506))

## [3.39.0](https://github.com/realgarit/phonedesk/compare/v3.38.0...v3.39.0) (2026-11-27)


### Features

* check which tenant the sign-ins reached, and restart a Graph sign-in that hangs ([5947d09](https://github.com/realgarit/phonedesk/commit/5947d094db511d308809b34cd3715021554d884b))
* check which tenant the sign-ins reached, and restart a Graph sign-in that hangs ([871b4d2](https://github.com/realgarit/phonedesk/commit/871b4d2dd4b13b8e3876bf53bbce3b0c8f20b51c))
* compare a customer's holiday list with the tenant and write the change table ([eccb0e3](https://github.com/realgarit/phonedesk/commit/eccb0e336ab4b27d8bec628ec17781443b7e9e35))
* compare a customer's holiday list with the tenant and write the change table ([be4ecb6](https://github.com/realgarit/phonedesk/commit/be4ecb657bc8d43c605f38d8a9a4642bd4e4fa7b))
* manage holiday schedules that exist, in the app and the MCP server ([39001a7](https://github.com/realgarit/phonedesk/commit/39001a752c50cceaf090f753ef523dab5d90dec3))
* manage holiday schedules that exist, in the app and the MCP server ([3cfa44f](https://github.com/realgarit/phonedesk/commit/3cfa44f85d3c780063ed7d07df66bc9e05c65837))
* phone number inventory with assign, move and unassign, in the app and the MCP server ([b3c5c70](https://github.com/realgarit/phonedesk/commit/b3c5c70f81ad086ef013731227c3424cda76ae9c))
* phone number inventory with assign, move and unassign, in the app and the MCP server ([575721f](https://github.com/realgarit/phonedesk/commit/575721faff7e84f85e675798dc80f15ce2aa93b1))
* upload audio for the right Teams application and back up what a holiday change touches ([068915f](https://github.com/realgarit/phonedesk/commit/068915f59bc9a7d7edaaca6ba2cebaab5217cd1c))
* upload audio for the right Teams application and back up what a holiday change touches ([b44168d](https://github.com/realgarit/phonedesk/commit/b44168d50467cbb6dbe6f075e76a4b7226365998))


### Bug Fixes

* back up only the rollout items that are saved ([5bd196e](https://github.com/realgarit/phonedesk/commit/5bd196e8c4a9918db01a89c78f07c25f229b6e90))
* block every desktop page on an identity problem, and bind a Graph sign-in to its attempt ([8613a43](https://github.com/realgarit/phonedesk/commit/8613a436a0cfc5062e265ad6e2d2f35ff61aeeda))
* do not count a switched-off holiday, a repeated line or an auto attendant the backup lacks ([c931237](https://github.com/realgarit/phonedesk/commit/c9312371fd60dd4f85bd3c530a544bde73933400))
* read only a holiday backup of the connected tenant for the change table ([76ecbb7](https://github.com/realgarit/phonedesk/commit/76ecbb7ae9d3567e065e0f0dbb420945e1fc4c9b))
* retry a retire run past schedules that are gone, and do not verify a rollout item without a source ([3b2aab1](https://github.com/realgarit/phonedesk/commit/3b2aab1fcba87d3d0eed253c26bada7ff184a820))
* use the documented number search parameter, read the inventory page by page, and do not confirm an unread result ([fbf56c5](https://github.com/realgarit/phonedesk/commit/fbf56c53101a8d5901a3c133da4a1e399f90e783))

## [3.38.0](https://github.com/realgarit/phonedesk/compare/v3.37.2...v3.38.0) (2026-11-26)


### Features

* route opening hours to the call queue and add an outbound caller ID setting ([c438665](https://github.com/realgarit/phonedesk/commit/c43866576c98b6deee0b878091dc46dc3088836d))
* route opening hours to the call queue and add an outbound caller ID setting ([2015bd8](https://github.com/realgarit/phonedesk/commit/2015bd880cf60c3f56d3529cc11aacf8ecf22fcc))

## [3.37.2](https://github.com/realgarit/phonedesk/compare/v3.37.1...v3.37.2) (2026-11-26)


### Bug Fixes

* keep apostrophes in spoken greetings and prompts ([590d27e](https://github.com/realgarit/phonedesk/commit/590d27ea42a9c8da5754e47a36eed568b3361525))
* keep apostrophes in spoken greetings and prompts ([559d4a8](https://github.com/realgarit/phonedesk/commit/559d4a8441848b4068bd53705fe9ee44e65f49a2))

## [3.37.1](https://github.com/realgarit/phonedesk/compare/v3.37.0...v3.37.1) (2026-11-26)


### Bug Fixes

* **mcp:** refuse a copy plan when the source call flow changed after the preview ([5f2a02d](https://github.com/realgarit/phonedesk/commit/5f2a02d1f3e106a5b811926169399a4c81f0749e))
* **mcp:** refuse a copy plan when the source call flow changed after the preview ([162d52c](https://github.com/realgarit/phonedesk/commit/162d52c69c26d37ef46f4cee6bce5958a301ef9e))

## [3.37.0](https://github.com/realgarit/phonedesk/compare/v3.36.0...v3.37.0) (2026-11-25)


### Features

* **mcp:** copy the call handling of a holiday schedule to a new schedule ([9f5d36f](https://github.com/realgarit/phonedesk/commit/9f5d36fadff1098bde796b2ea7ae91e6e96cfb74))
* **mcp:** copy the call handling of a holiday schedule to a new schedule ([5642e91](https://github.com/realgarit/phonedesk/commit/5642e91ed5503d4ff858a761159507a6d9a9b5b8))


### Bug Fixes

* **mcp:** judge the expiry of a holiday schedule on the clock of the auto attendant ([0015c8e](https://github.com/realgarit/phonedesk/commit/0015c8e7a3ed514c9445bd83214e2fd40ab43113))
* **mcp:** write the new holiday code without collection expressions ([a50b58b](https://github.com/realgarit/phonedesk/commit/a50b58be23d067cc0c9b7b8c00853802166af4d5))

## [3.36.0](https://github.com/realgarit/phonedesk/compare/v3.35.3...v3.36.0) (2026-11-25)


### Features

* **mcp:** label additional cantonal rest days like the desktop picker ([cb08282](https://github.com/realgarit/phonedesk/commit/cb082821508779bebf34f5dac741b1f739a2cbec))


### Bug Fixes

* **mcp:** check values the desktop app keeps right through its controls ([1600245](https://github.com/realgarit/phonedesk/commit/16002450cef2b39c667ac941902db6b5935e434e))
* **mcp:** check values the desktop app keeps right through its controls ([02a7103](https://github.com/realgarit/phonedesk/commit/02a7103c4183dbb14095cacd649456060494971f))
* **mcp:** keep the pre-change backup marked after a later backup ([854795b](https://github.com/realgarit/phonedesk/commit/854795ba2ae5bb56c11633b1757a69e16e7afcf8))
* **mcp:** make holiday regions selectable and add swiss_holidays_apply ([ffd773d](https://github.com/realgarit/phonedesk/commit/ffd773d487a0663629cae90bd33124cca31d9c57))
* **mcp:** make holiday regions selectable and add swiss_holidays_apply ([da51cfb](https://github.com/realgarit/phonedesk/commit/da51cfbc4e82f76e16cf807bb2928e2ae8f769dc))
* **mcp:** make swiss_holidays_apply add-only ([693af70](https://github.com/realgarit/phonedesk/commit/693af709b93d5fc68b95ec3953b52773f9d4d756))

## [3.35.3](https://github.com/realgarit/phonedesk/compare/v3.35.2...v3.35.3) (2026-11-24)


### Bug Fixes

* **mcp:** correct what a real AI client run found in the tools ([73f81e7](https://github.com/realgarit/phonedesk/commit/73f81e70602f1011de96b7ced66308eda8d698a0))
* **mcp:** correct what a real AI client run found in the tools ([1913e9b](https://github.com/realgarit/phonedesk/commit/1913e9b5ac762d210f50d01ccd5bd6923ed5c7ff))

## [3.35.2](https://github.com/realgarit/phonedesk/compare/v3.35.1...v3.35.2) (2026-11-24)


### Bug Fixes

* **mcp:** record objects of failed bulk runs that a later run reuses ([3f93837](https://github.com/realgarit/phonedesk/commit/3f93837d80fedf57a74ae9739ee994940903267c))
* **mcp:** record objects of failed bulk runs that a later run reuses ([9e5244e](https://github.com/realgarit/phonedesk/commit/9e5244ee952ef3f4684539ca7ab3ae83b0f49221))

## [3.35.1](https://github.com/realgarit/phonedesk/compare/v3.35.0...v3.35.1) (2026-11-24)


### Bug Fixes

* confirm late module errors in the tenant and track failed creates ([54cbee2](https://github.com/realgarit/phonedesk/commit/54cbee2eebe59b43bac38480d4e228863e202824))
* harden the MCP delete guard and handle late module errors ([88e22b4](https://github.com/realgarit/phonedesk/commit/88e22b45ed5b29ec53f9d709b99f86b13468566c))
* keep a failed auto attendant update reported as failed ([a0b4c81](https://github.com/realgarit/phonedesk/commit/a0b4c81a4b1dff7805ee1162a488251d8293d394))
* keep script output when a cmdlet writes a null value, add release_phone_number ([fccef03](https://github.com/realgarit/phonedesk/commit/fccef03e46a9635a397a0e8101c6243510c5fe72))
* record an object after a failed create only when the tenant has it ([1ade545](https://github.com/realgarit/phonedesk/commit/1ade545e0c934e77e51fb0411bf0d495bcd4e3b1))
* release only unassigned Direct Routing numbers, without the -Force switch ([72c727f](https://github.com/realgarit/phonedesk/commit/72c727fd09d68fa8c1f310fc9bd3f440eb0a1aeb))
* verify the object ID before an MCP delete and scope the snapshot cache ([c01bfc2](https://github.com/realgarit/phonedesk/commit/c01bfc2f8eb59d13de5580b111601b8c2f7e58a2))

## [3.35.0](https://github.com/realgarit/phonedesk/compare/v3.34.3...v3.35.0) (2026-11-24)


### Features

* add an MCP server for AI clients ([6f4e076](https://github.com/realgarit/phonedesk/commit/6f4e076d0ac5fbbb872317d62b85177448cae189))
* add MCP server spike with sign-in and topology tools ([019bba7](https://github.com/realgarit/phonedesk/commit/019bba7654ce3f716d8627f4b81ad4bfb3b33e2f))
* add the complete MCP tool set ([6394db7](https://github.com/realgarit/phonedesk/commit/6394db723ade5b9ad4408a53455273c8d98325db))


### Bug Fixes

* accept an informational cmdlet warning in the tenant snapshot ([866a81b](https://github.com/realgarit/phonedesk/commit/866a81b8a70bf30e2a81d4b7d50afa5805c9493e))
* correct MCP bulk validation and verify deletes in the tenant ([6d9a13c](https://github.com/realgarit/phonedesk/commit/6d9a13cee26c69a4f4dbca3aaf2d6402d5f5d434))
* end an MCP sign-in that nobody completes ([beaa3ca](https://github.com/realgarit/phonedesk/commit/beaa3ca569fd4546796a6f97b66af1d8fa080e6a))
* harden the MCP delete guard and file tools ([f6a05f6](https://github.com/realgarit/phonedesk/commit/f6a05f6ec45a280b400b635be5ad59f4aadf098c))
* keep a group's object ID when its name contains the separator ([cced87e](https://github.com/realgarit/phonedesk/commit/cced87eb09b0855604062b2b94f53caa43d5507b))
* let an MCP sign-in continue across calls ([7e3f0b5](https://github.com/realgarit/phonedesk/commit/7e3f0b59b8cd3fe4f6b24bffb0475b2c03523619))

## [3.34.3](https://github.com/realgarit/phonedesk/compare/v3.34.2...v3.34.3) (2026-11-02)


### Bug Fixes

* **deps:** bump bundled PowerShell module versions ([57758d5](https://github.com/realgarit/phonedesk/commit/57758d5e64457443613238c5ba1b1e96f7849a22))
* **deps:** bump bundled PowerShell module versions ([2b07c5f](https://github.com/realgarit/phonedesk/commit/2b07c5f939fc5bcd8565778ba7814ae89d6b4bfb))

## [3.34.2](https://github.com/realgarit/phonedesk/compare/v3.34.1...v3.34.2) (2026-10-31)


### Bug Fixes

* **release:** retire the PhoneDesk Classic Store product and release 3.34.2 ([2ee93ab](https://github.com/realgarit/phonedesk/commit/2ee93abab981591c794d9b6aca8098d1d2cdbbb2))
* **release:** retire the PhoneDesk Classic Store product and release 3.34.2 ([3a2a994](https://github.com/realgarit/phonedesk/commit/3a2a9947142afdaf1ba270c03b29a5ec594c0668))

## [3.34.1](https://github.com/realgarit/phonedesk/compare/v3.34.0...v3.34.1) (2026-10-31)


### Bug Fixes

* **release:** publish 3.34.1 after the Microsoft Store cutover ([163c8c8](https://github.com/realgarit/phonedesk/commit/163c8c8145962728094b4ce07f3a4142f6ca32d8))
* **release:** publish 3.34.1 after the Microsoft Store cutover ([b4a0cd1](https://github.com/realgarit/phonedesk/commit/b4a0cd1a0d141a623f2bd153f916ef1ece2268b2))

## [3.34.0](https://github.com/realgarit/phonedesk/compare/v3.33.0...v3.34.0) (2026-10-31)


### Features

* build an MSIX package for Microsoft Store delivery ([86661f8](https://github.com/realgarit/phonedesk/commit/86661f866f79dbf74be8d8e341c5875a263b19df))
* Microsoft Store delivery as MSIX package ([68346d1](https://github.com/realgarit/phonedesk/commit/68346d1f6dc54b100fb41a8d254ba955623df382))


### Bug Fixes

* load bundled Microsoft.Graph modules by manifest path ([e16e057](https://github.com/realgarit/phonedesk/commit/e16e057692cc67822a70c2e61d12f50915639c3d))

## [3.33.0](https://github.com/realgarit/phonedesk/compare/v3.32.0...v3.33.0) (2026-10-21)


### Features

* reliable Guided Setup verified in a live tenant, safe deletes ([df7f09a](https://github.com/realgarit/phonedesk/commit/df7f09ac8c0e8018ef4d98b3eb73555e1c6887ed))
* reliable Guided Setup, verified in a live tenant ([0115a7f](https://github.com/realgarit/phonedesk/commit/0115a7f183ba699dcffae47abb98db5cc56f6fa1))


### Bug Fixes

* apply changed settings on re-run, per-step fingerprint, strict DNS check ([04bb123](https://github.com/realgarit/phonedesk/commit/04bb12360cb845bf7a8187380874dffb98c223dc))
* reliable Guided Setup resource accounts, scripts and progress ([2620df2](https://github.com/realgarit/phonedesk/commit/2620df20013747d7f8e2113eea616937d9f36b7a))

## [3.32.0](https://github.com/realgarit/phonedesk/compare/v3.31.1...v3.32.0) (2026-10-19)


### Features

* **macos:** require macOS 15 Sequoia or later ([9ece5c0](https://github.com/realgarit/phonedesk/commit/9ece5c0bfd2a98be21f953c7fd3e59a2b2595da0))
* **macos:** require macOS 15 Sequoia or later ([0898da4](https://github.com/realgarit/phonedesk/commit/0898da4edbd4d4ef71e94b6bf8fc20cc4e8e546d))

## [3.31.1](https://github.com/realgarit/phonedesk/compare/v3.31.0...v3.31.1) (2026-10-17)


### Bug Fixes

* keep the same-organization sign-in requirement visible ([3d92c1b](https://github.com/realgarit/phonedesk/commit/3d92c1b5d54102e69b9ce1ee0324f0e7fe664b80))
* keep the same-organization sign-in requirement visible ([5d4cb6c](https://github.com/realgarit/phonedesk/commit/5d4cb6c032432f4df6f2396958da5a080aaa8d61))

## [3.31.0](https://github.com/realgarit/phonedesk/compare/v3.30.0...v3.31.0) (2026-10-14)


### Features

* simplify beginner navigation and contextual help ([178d226](https://github.com/realgarit/phonedesk/commit/178d226fb9429c88df38beb5c4c427a9b67f53a7))
* simplify beginner navigation and contextual help ([545bb45](https://github.com/realgarit/phonedesk/commit/545bb45f5664a76697d5add52fa136c742222264))


### Bug Fixes

* highlight the active page when the window opens ([0a9ff43](https://github.com/realgarit/phonedesk/commit/0a9ff43ae38bb8a7c8781fc481c8f57a974ff0be))
* keep readiness prerequisites visible and support CI parsing ([3b8df52](https://github.com/realgarit/phonedesk/commit/3b8df52bebde7eaac18b8d2a7954e503da1cf330))

## [3.30.0](https://github.com/realgarit/phonedesk/compare/v3.29.4...v3.30.0) (2026-10-14)


### Features

* classify Swiss holidays and complete regional calendars ([b4e652f](https://github.com/realgarit/phonedesk/commit/b4e652fda9ebf30a1f48e7e4642fa4002621626f))
* classify Swiss holidays and complete regional calendars ([8241ece](https://github.com/realgarit/phonedesk/commit/8241ece71a9fa97fb5cdf89932631aa8e1e34b4e))

## [3.29.4](https://github.com/realgarit/phonedesk/compare/v3.29.3...v3.29.4) (2026-10-13)


### Bug Fixes

* anchor module release after the latest published version ([c8ad17b](https://github.com/realgarit/phonedesk/commit/c8ad17b0dc11289dba4a371d7cd91119836466df))
* anchor module release after the latest published version ([c8ad17b](https://github.com/realgarit/phonedesk/commit/c8ad17b0dc11289dba4a371d7cd91119836466df))
* anchor module release after the latest published version ([748c302](https://github.com/realgarit/phonedesk/commit/748c3025e293b6cadc9422c2c35d875f299d676d))
* **deps:** update bundled Teams and Graph modules for 3.29.4 ([dac01a2](https://github.com/realgarit/phonedesk/commit/dac01a242d9acd3223cc79adb37c18a46558e660))
* **deps:** update bundled Teams and Graph modules for 3.29.4 ([dac01a2](https://github.com/realgarit/phonedesk/commit/dac01a242d9acd3223cc79adb37c18a46558e660))
* **deps:** update bundled Teams and Graph modules for 3.29.4 ([eb6f84b](https://github.com/realgarit/phonedesk/commit/eb6f84bb36f6c722c707f89aebc52df46e04b533))

## [3.29.3](https://github.com/realgarit/phonedesk/compare/v3.29.2...v3.29.3) (2026-10-12)


### Bug Fixes

* **ci:** satisfy dependency rollout security checks ([187ffd0](https://github.com/realgarit/phonedesk/commit/187ffd07a2f0dc825f07a0e100f308e1b8a3c502))
* **deps:** align compatible Avalonia packages ([54b23ff](https://github.com/realgarit/phonedesk/commit/54b23ffa0dd30f183fecb50a66c4c1d4bdd783bc))
* **deps:** validate schedules and close security blockers ([09a4e68](https://github.com/realgarit/phonedesk/commit/09a4e6803d2431e1102485d7c9caaa7540dd9565))

## [3.29.2](https://github.com/realgarit/phonedesk/compare/v3.29.1...v3.29.2) (2026-09-26)


### Bug Fixes

* **ci:** harden Semgrep review ([c98461f](https://github.com/realgarit/phonedesk/commit/c98461f846e3d28902d509c7daaccd9ef7f619a3))
* **ci:** harden Semgrep review ([5991b6d](https://github.com/realgarit/phonedesk/commit/5991b6dc7898ecccd4f5707b782b9bc8aa377f3f))
* select bundled Teams module before authentication ([f210dcf](https://github.com/realgarit/phonedesk/commit/f210dcf4539f9708504f040353d7729073673e88))
* select bundled Teams module before authentication ([15bc53e](https://github.com/realgarit/phonedesk/commit/15bc53ed8d688e3b3dae805e4df176bc12895967))

## [3.29.1](https://github.com/realgarit/phonedesk/compare/v3.29.0...v3.29.1) (2026-09-09)


### Bug Fixes

* restore Windows Teams sign-in ([29022c7](https://github.com/realgarit/phonedesk/commit/29022c7691c05c0b4c83c5bc96a0355d24e67fa7))
* restore Windows Teams sign-in ([82107b7](https://github.com/realgarit/phonedesk/commit/82107b76dc422ad25c74a4613b1ca41839d88dea))

## [3.29.0](https://github.com/realgarit/phonedesk/compare/v3.28.0...v3.29.0) (2026-09-08)


### Features

* add read-only tenant health checks ([f9094e7](https://github.com/realgarit/phonedesk/commit/f9094e780b505e1636120b8645b6b4d85074c709))
* add tenant health checks ([10a3263](https://github.com/realgarit/phonedesk/commit/10a326395711369798c765a9c543211185cb2057))


### Bug Fixes

* place health findings appendix at report end ([e0a63ba](https://github.com/realgarit/phonedesk/commit/e0a63ba431046c9a4c2163ba1adb1e6a7ae20cfc))

## [3.28.0](https://github.com/realgarit/phonedesk/compare/v3.27.2...v3.28.0) (2026-09-07)


### Features

* complete live tenant snapshots for issue [#71](https://github.com/realgarit/phonedesk/issues/71) ([d0f3566](https://github.com/realgarit/phonedesk/commit/d0f356694d0503d59ca924e9b001c981b1875d1e))
* complete live tenant topology snapshots ([1f7c3cb](https://github.com/realgarit/phonedesk/commit/1f7c3cb970eac9089b476dd2ed5d3974c3f54bc5))


### Bug Fixes

* preserve duplicate tenant object names ([18d28b2](https://github.com/realgarit/phonedesk/commit/18d28b282bb73a6c03468c3b49afd6e3af843acc))
* stabilize ambiguous snapshot detail identity ([b4fea0b](https://github.com/realgarit/phonedesk/commit/b4fea0b2a6fb167791c95d8310c6347282b12bb3))
* support multiple resource associations ([94de781](https://github.com/realgarit/phonedesk/commit/94de781be26ab410972b333ed31555c3c8f107b5))

## [3.27.2](https://github.com/realgarit/phonedesk/compare/v3.27.1...v3.27.2) (2026-09-05)


### Bug Fixes

* explain Teams telephony for first-time operators ([915e03f](https://github.com/realgarit/phonedesk/commit/915e03f42778e248e8b4cd9a46726ef2543a5d3e))
* explain Teams telephony for first-time operators ([df9edbe](https://github.com/realgarit/phonedesk/commit/df9edbef97b8d0e457c49106c942eca1bcc13efb))

## [3.27.1](https://github.com/realgarit/phonedesk/compare/v3.26.1...v3.27.1) (2026-09-05)


### Features

* add tenant configuration portability and drift ([67f9719](https://github.com/realgarit/phonedesk/commit/67f9719a6199599526e7af0740b39ae8909d0b4b))
* add tenant configuration portability and drift ([e02eec8](https://github.com/realgarit/phonedesk/commit/e02eec8a746811f0c70510750e24bc02f4dbcef2))


### Bug Fixes

* clarify portability actions and test release scripts ([aa68670](https://github.com/realgarit/phonedesk/commit/aa68670b1916a93305b13025f1d43f058596dcb9))
* clarify setup screens and reject incomplete schedules ([d6dd11b](https://github.com/realgarit/phonedesk/commit/d6dd11b8f08d1168912cdf81a1f76c98e7e9204b))
* finish configuration readability for 3.27.1 ([f290a80](https://github.com/realgarit/phonedesk/commit/f290a80a55b3337aaa47b0943c38e7e70c287143))
* keep CI script validation portable and parseable ([0657579](https://github.com/realgarit/phonedesk/commit/0657579eaf8e22736845b9d758398f2a7fae78d4))
* keep configuration labels and wizard step names visible ([135163d](https://github.com/realgarit/phonedesk/commit/135163d537ff4dd640886fde93e0ce25c356aa4d))
* preserve optional holiday end times ([f3f81e2](https://github.com/realgarit/phonedesk/commit/f3f81e22a791a7e8637761b681c6aa0e2e399d16))
* reject incomplete imported weekly schedules ([370b3f3](https://github.com/realgarit/phonedesk/commit/370b3f3bf8a730216b94add77a09fa71fb12488c))

## [3.26.1](https://github.com/realgarit/phonedesk/compare/v3.26.0...v3.26.1) (2026-08-22)


### Bug Fixes

* compact wizard readiness validation ([80985bb](https://github.com/realgarit/phonedesk/commit/80985bb132a9a4f5284ffd98911b46a31fcb3baa))
* compact wizard readiness validation ([c472025](https://github.com/realgarit/phonedesk/commit/c4720252841cb78c25dd3eb5facdab5c9f283866))
* fail closed on review transport errors ([b034564](https://github.com/realgarit/phonedesk/commit/b0345644855d772c67f1e695ac04c2a637157567))
* pin review workflow dependencies ([496e0c8](https://github.com/realgarit/phonedesk/commit/496e0c8c81d5f2c437aa512ddddaa41bc2a264e7))

## [3.26.0](https://github.com/realgarit/phonedesk/compare/v3.25.0...v3.26.0) (2026-08-22)


### Features

* add German localization and localization guard ([0ca38f4](https://github.com/realgarit/phonedesk/commit/0ca38f46a2133c2f794e096fae0f27e637f2b482))
* add typed localization service ([e90e041](https://github.com/realgarit/phonedesk/commit/e90e041a2294189951729b43dc6bb5d777c48cf8))
* complete German localization and guard ([c4adfc2](https://github.com/realgarit/phonedesk/commit/c4adfc229b1670d39837d7e6afd8937a1598411c))
* localize onboarding and reporting pages ([951ca13](https://github.com/realgarit/phonedesk/commit/951ca13d1c0b471396dd44252e92f1eec78170ae))
* localize provisioning pages ([95a1d03](https://github.com/realgarit/phonedesk/commit/95a1d038f5ea11bc036c5dabafa975f5247ed10b))
* localize runtime messages and dialogs ([503f1ab](https://github.com/realgarit/phonedesk/commit/503f1ab36bced706ad0843c43db36dc5e892b9e0))
* localize shell and settings ([dd79c8f](https://github.com/realgarit/phonedesk/commit/dd79c8f6f2708106a65e46d962e57ee8dd101ec5))
* wire live localization resources ([f06398c](https://github.com/realgarit/phonedesk/commit/f06398c22ae13352cd854a79863771ed7e993aef))


### Bug Fixes

* address localization review findings ([eb499b4](https://github.com/realgarit/phonedesk/commit/eb499b497f46126e2a53f403b171c3a87b63f5a8))
* address task 1 review findings ([b68ab6e](https://github.com/realgarit/phonedesk/commit/b68ab6e946da02255f56198544c2c753f370bc90))
* address Task 4 localization review ([b2daa1b](https://github.com/realgarit/phonedesk/commit/b2daa1b7dede36e998d464a3ca634415fb8690a3))
* address Task 5 screenshot review ([a93a5ec](https://github.com/realgarit/phonedesk/commit/a93a5ec6c955a185db61f3fd4aa741810a3cb15f))
* complete German catalog wording ([e3b976e](https://github.com/realgarit/phonedesk/commit/e3b976ea1b5977cbeed3e7dd1fda162ed9ff850c))
* complete runtime localization coverage ([91b7c32](https://github.com/realgarit/phonedesk/commit/91b7c323d9128de355b249ca105ef6c26795464a))
* complete runtime localization review ([a2692b3](https://github.com/realgarit/phonedesk/commit/a2692b34031dcb1ff60ae48c682d82adcf1bce6e))
* localize runtime messages cluster A ([66444d9](https://github.com/realgarit/phonedesk/commit/66444d9c1036c9ba2e1fdefb00e22ba32c991be8))
* localize runtime messages cluster B1 ([837a4ff](https://github.com/realgarit/phonedesk/commit/837a4ff8a9c9d954826c29ebadc1b7c3f30ecc8e))
* localize runtime messages cluster B2 ([6cdc139](https://github.com/realgarit/phonedesk/commit/6cdc1392249b5295173eb6022e9e852fd0da42d6))
* localize toggle state labels ([ede07b3](https://github.com/realgarit/phonedesk/commit/ede07b3b2c42b991c734a333784c22c4d6cb90ad))
* localize wizard runtime surface ([9865b32](https://github.com/realgarit/phonedesk/commit/9865b3299db73c0f310f343aecbcbb01d4b82c8d))
* locate solution on case-sensitive filesystems ([c51219b](https://github.com/realgarit/phonedesk/commit/c51219bd7f8319d2adeb4117aefe9fc6501f043c))
* preserve four-part release manifest version ([46beeeb](https://github.com/realgarit/phonedesk/commit/46beeeb2f77f396afe701cba99ed98e74b0f9148))
* preserve four-part release manifest version ([#172](https://github.com/realgarit/phonedesk/issues/172)) ([aacc8a9](https://github.com/realgarit/phonedesk/commit/aacc8a94949c8b900f0686701c532d285e0e276d))
* preserve wizard technical preview labels ([5f47884](https://github.com/realgarit/phonedesk/commit/5f4788430325912ca4ee157183e87ba3fd1d860f))
* refine German terminology ([8001d21](https://github.com/realgarit/phonedesk/commit/8001d2169ca1e7ce6348f172a43e242cee90dec0))
* refresh localized update banner ([77cfc57](https://github.com/realgarit/phonedesk/commit/77cfc57774325badf4a649ae0265187431b53be8))

## [3.25.0](https://github.com/realgarit/phonedesk/compare/v3.24.2...v3.25.0) (2026-08-21)


### Features

* harden first-run onboarding ([95d9212](https://github.com/realgarit/phonedesk/commit/95d9212f21e5aea6c33e030f8ef7945541ac893b))
* harden first-run onboarding ([f61a149](https://github.com/realgarit/phonedesk/commit/f61a14905e7cae6ffef460ec40a6b6e5670971c4))

## [3.24.2](https://github.com/realgarit/phonedesk/compare/v3.24.0...v3.24.2) (2026-08-10)


### Bug Fixes

* **ci:** consolidate release version validation ([c62a7ec](https://github.com/realgarit/phonedesk/commit/c62a7ecac29c59b01ce3102a3ed976d18737dd81))
* **ci:** pin workflow action revisions ([356e4c1](https://github.com/realgarit/phonedesk/commit/356e4c19a6e8502e90da6462e530cc4f5ca5a046))
* **release:** recover pending 3.24.2 release ([7295d37](https://github.com/realgarit/phonedesk/commit/7295d375207e8c30fef5be659f5317418cf21dc4))
* repair release flow and recover v3.24.2 ([03f5bfc](https://github.com/realgarit/phonedesk/commit/03f5bfc7e20ee310677f2157f194a6e5f5ab218a))

## [3.24.0](https://github.com/realgarit/phonedesk/compare/v3.23.1...v3.24.0) (2026-07-21)


### Features

* rebrand to PhoneDesk ([3ecd19e](https://github.com/realgarit/phonedesk/commit/3ecd19ed661f5181d0260a0704bdcd9fabd5a2e8))
* rebrand to PhoneDesk ([7ae6976](https://github.com/realgarit/phonedesk/commit/7ae69768ce2729ed792a47c5bfd3525d2c99a518))

## [3.23.1](https://github.com/realgarit/teams-phonemanager/compare/v3.23.0...v3.23.1) (2026-07-21)


### Bug Fixes

* make responses API authentication configurable ([dedfb24](https://github.com/realgarit/teams-phonemanager/commit/dedfb24d1541bcbd860bb6bb7561b7e16205e3ca))
* repair responses API review provider ([5a3662e](https://github.com/realgarit/teams-phonemanager/commit/5a3662ea5ef2e19bf869ed5e8f44951e87a86618))
* resolve vulnerable cryptography dependency ([0aff78d](https://github.com/realgarit/teams-phonemanager/commit/0aff78d940435e4e00a7c8469f3092770290951a))

## [3.23.0](https://github.com/realgarit/teams-phonemanager/compare/v3.22.3...v3.23.0) (2026-07-20)


### Features

* add SCREENSHOT_FRAMELESS mode to screenshot generator ([a9fa1db](https://github.com/realgarit/teams-phonemanager/commit/a9fa1dbf9d9db08277c2c936cda635b7db83d28a))
* add SCREENSHOT_FRAMELESS mode to screenshot generator ([85e8ab9](https://github.com/realgarit/teams-phonemanager/commit/85e8ab931dd5b1096d9f3ac1ad4874dca2b03ab8))

## [3.22.3](https://github.com/realgarit/teams-phonemanager/compare/v3.22.2...v3.22.3) (2026-07-19)


### Bug Fixes

* **ci:** use lowercase scripts/ paths in build.yml (Linux CI fix) ([b61ee9d](https://github.com/realgarit/teams-phonemanager/commit/b61ee9dced71e67e786687c40b0c1fc1fef1e9f3))

## [3.22.2](https://github.com/realgarit/teams-phonemanager/compare/v3.22.1...v3.22.2) (2026-07-19)


### Bug Fixes

* **ci:** use bash prefix for invoke-model.sh to fix permission error ([db38834](https://github.com/realgarit/teams-phonemanager/commit/db388346626e517cf227b609acf5135870c07403))
* **security:** pin GitHub Actions to commit SHAs — upgrade checkout + setup-dotnet to v5 (Node 24) ([01779db](https://github.com/realgarit/teams-phonemanager/commit/01779dbcde4c16674a7df3f9e1f5c84a524086e5))
* use lowercase paths in ModuleVersionsFileTests directory walk ([4e9161a](https://github.com/realgarit/teams-phonemanager/commit/4e9161a7ab214770d40b4bc1d28782e04031308a))
* use lowercase scripts path for module-versions.json references ([b89bef9](https://github.com/realgarit/teams-phonemanager/commit/b89bef9a3443ca24e94baa58b9276abd9d86483f))

## [3.22.1](https://github.com/realgarit/teams-phonemanager/compare/v3.22.0...v3.22.1) (2026-07-17)


### Bug Fixes

* column collisions, missing ellipsis, and empty-state wrapping across list pages ([a5bae79](https://github.com/realgarit/teams-phonemanager/commit/a5bae7942aa1774776e767d3c6d95775903a71b7))
* dashboard list secondary columns clipped under scrollbar at narrow widths ([1b5b503](https://github.com/realgarit/teams-phonemanager/commit/1b5b503a377e34ffafd925fc7e315bd3c1288544))
* text overflow and alignment issues in history, dashboard, and dry-run UI ([833b5b8](https://github.com/realgarit/teams-phonemanager/commit/833b5b8237cfe6ab2795b1f8d71db39f6330b941))
* text overflow and alignment issues in history, dashboard, and dry-run UI ([86c6482](https://github.com/realgarit/teams-phonemanager/commit/86c6482e96decd2aaf5dc170aea1f681c7a1304f))

## [3.22.0](https://github.com/realgarit/teams-phonemanager/compare/v3.21.9...v3.22.0) (2026-07-16)


### Features

* dry-run preview with exportable plan for wizard and bulk operations ([065fa62](https://github.com/realgarit/teams-phonemanager/commit/065fa623b785236f5e6a0d93a8377add58c20ac6))
* dry-run preview with exportable plan for wizard and bulk operations ([e2b951c](https://github.com/realgarit/teams-phonemanager/commit/e2b951c3a1d5c6a879ceca8c3ad62c2be98534f9)), closes [#68](https://github.com/realgarit/teams-phonemanager/issues/68)
* persistent audit log with in-app history viewer ([1b2ae9a](https://github.com/realgarit/teams-phonemanager/commit/1b2ae9ad737575cb6ef991fa667af469ba3938da))
* persistent audit log with in-app history viewer ([fd90a24](https://github.com/realgarit/teams-phonemanager/commit/fd90a24303c947fdaaf449099dd67aa7e092f610))
* pin bundled module versions and show them in About ([6c6e45f](https://github.com/realgarit/teams-phonemanager/commit/6c6e45f716aae21daba864d6cbaea5bba669f162))
* pin bundled module versions and show them in About ([35f27a5](https://github.com/realgarit/teams-phonemanager/commit/35f27a57fc52c980eba3ddc38fe314f94151fd6e))
* read-only tenant dashboard with topology and orphan detection ([bf7335b](https://github.com/realgarit/teams-phonemanager/commit/bf7335bbc4f92296124f71748ee720dca6919db5))
* read-only tenant dashboard with topology and orphan detection ([e66c8fa](https://github.com/realgarit/teams-phonemanager/commit/e66c8fabff33a19bee6407ac1793969c68895200))


### Bug Fixes

* pin bundled modules to current latest stable versions ([bd08efd](https://github.com/realgarit/teams-phonemanager/commit/bd08efd042d04eb9658dfe5087810472900442db))

## [3.21.9](https://github.com/realgarit/teams-phonemanager/compare/v3.21.8...v3.21.9) (2026-07-16)


### Bug Fixes

* block wizard advancement past a failed step ([9882174](https://github.com/realgarit/teams-phonemanager/commit/988217402f8b9cf322e229a1ff57d329c495a01a))
* block wizard advancement past a failed step ([c9086bd](https://github.com/realgarit/teams-phonemanager/commit/c9086bd4ce4665b984cbe1406390097c9ef4e709))
* strip UTF-8 BOM from CSV headers in bulk operations ([75e15c7](https://github.com/realgarit/teams-phonemanager/commit/75e15c74d7ee8f897145cd96485d7e0b089d48ca))
* strip UTF-8 BOM from CSV headers in bulk operations ([c796dcd](https://github.com/realgarit/teams-phonemanager/commit/c796dcd3c3f4486de68a75a0235b67773625e123))

## [3.21.8](https://github.com/realgarit/teams-phonemanager/compare/v3.21.7...v3.21.8) (2026-07-13)


### Bug Fixes

* add force-tag-creation to prevent duplicate release PRs ([ad6ae21](https://github.com/realgarit/teams-phonemanager/commit/ad6ae21d6cd645c8c9d3beb4f3adc28b47c4ce8a))
* add force-tag-creation to prevent duplicate release PRs ([ad6ae21](https://github.com/realgarit/teams-phonemanager/commit/ad6ae21d6cd645c8c9d3beb4f3adc28b47c4ce8a))
* add force-tag-creation to prevent duplicate release PRs ([238f4ad](https://github.com/realgarit/teams-phonemanager/commit/238f4ad22a7d6fd3ed74986bdbc32f73fc5e5446))
* sidebar brand and footer spacing ([349027c](https://github.com/realgarit/teams-phonemanager/commit/349027cadbc5537f36f662429e8210c7ff4061d3))
* sidebar brand and footer spacing ([349027c](https://github.com/realgarit/teams-phonemanager/commit/349027cadbc5537f36f662429e8210c7ff4061d3))
* sidebar brand and footer spacing cleanup ([80a1933](https://github.com/realgarit/teams-phonemanager/commit/80a19335142f0a09834b189aa918fcb4d53368f3))

## [3.21.7](https://github.com/realgarit/teams-phonemanager/compare/v3.21.6...v3.21.7) (2026-07-13)


### Bug Fixes

* move last-release-sha to root level where release-please actually reads it ([#125](https://github.com/realgarit/teams-phonemanager/issues/125)) ([69f1019](https://github.com/realgarit/teams-phonemanager/commit/69f101957dd0104875c62ca58fd5b52e62d57d1e))

## [3.21.6](https://github.com/realgarit/teams-phonemanager/compare/v3.21.5...v3.21.6) (2026-07-13)


### Bug Fixes

* prevent phantom v4.0.0 by anchoring release-please with last-release-sha ([2124de5](https://github.com/realgarit/teams-phonemanager/commit/2124de5296d947886339d52fe60b5336438a2983))
* prevent phantom v4.0.0 by anchoring release-please with last-release-sha ([b8e915e](https://github.com/realgarit/teams-phonemanager/commit/b8e915ebdf18bec5b2b376e6b3cadb022a373e8d))

## [3.21.5](https://github.com/realgarit/teams-phonemanager/compare/v3.21.4...v3.21.5) (2026-07-13)


### Bug Fixes

* upgrade to release-please v5 and fix CI checkout race ([4734209](https://github.com/realgarit/teams-phonemanager/commit/47342098ca55c2f59eb2de35de9cf4de12513fa9))
* upgrade to release-please v5 and stop phantom v4.0.0 PRs ([fb336d6](https://github.com/realgarit/teams-phonemanager/commit/fb336d65cfcd1eaa160de1ff7f5a33d572f48a13))

## [3.21.4](https://github.com/realgarit/teams-phonemanager/compare/v3.21.3...v3.21.4) (2026-07-13)


### Bug Fixes

* correct Swiss canton holidays against official canton Gesetzessammlungen ([4ebded4](https://github.com/realgarit/teams-phonemanager/commit/4ebded4594ce78a225d920afa4f947aa76041fcb))

## [3.21.3](https://github.com/realgarit/teams-phonemanager/compare/v3.21.3...v3.21.3) (2026-07-13)


### ⚠ BREAKING CHANGES

* ViewModel constructors now require ISharedStateService and IDialogService parameters

### Features

* **#61:** fully async PowerShell execution with progress and cancellation ([77c3d91](https://github.com/realgarit/teams-phonemanager/commit/77c3d91df6de5200bc7d68dc4809ef65bbe016ca))
* **#62:** enable throttle retry on idempotent read paths; note bulk pacer status ([f3e3495](https://github.com/realgarit/teams-phonemanager/commit/f3e34953f70d9e64ad16302638f8538df9c1ff0f))
* **#62:** Graph/Teams throttling (429) retry with backoff and pacing ([4980260](https://github.com/realgarit/teams-phonemanager/commit/4980260159aa246d5e9cdd7246ce2677da6a396b))
* Add Auto Attendant configuration dialog with greeting and routing options ([8716614](https://github.com/realgarit/teams-phonemanager/commit/871661443917e8b735d1e888f02c2948cad7d660))
* add call queue view and functionality; patch: fix Handling userPrincipalName already exists error; fix Handling Cannot process argument transformation on parameter ConfigurationId error; fix Error Handling ([c7aa39f](https://github.com/realgarit/teams-phonemanager/commit/c7aa39fe679e4d732a08ae85baf76d285946b78b))
* add check powershell modules; fix initializing and loop while importing ([19de21e](https://github.com/realgarit/teams-phonemanager/commit/19de21ea9256fb9a3029a65dcbe214677b0876a9))
* add documentation, wizard, and bulk operations pages with script preview dialogs ([0406e3d](https://github.com/realgarit/teams-phonemanager/commit/0406e3dc3624b246eff7a1b6a312a46338bccc7b))
* add license to Resource Account; patch: fix to InvokeMgGraphReq… ([6d6271e](https://github.com/realgarit/teams-phonemanager/commit/6d6271e68206462c1835641bd2bacadd481b1c97))
* add license to Resource Account; patch: fix to InvokeMgGraphRequest due to changes from Microsoft; add message about waiting time ; fix ArgumentNullException ([c5c6360](https://github.com/realgarit/teams-phonemanager/commit/c5c636080da29a27d70b97a9e5212842f771138a))
* add license to Resource Account; patch: fix to InvokeMgGraphRequest due to changes from Microsoft; add message about waiting time; fix ArgumentNullException ([58ce130](https://github.com/realgarit/teams-phonemanager/commit/58ce13018a75e8be89ae0e4b0e169dbeb635b6f2))
* add loggingservice; add powershell service; add all pages; fix theme; fix text and UI elements; change sidebar; fix settings icon and bottom bar misplacement; design welcome page; improve logging with clipboard functionality ([84c6f7d](https://github.com/realgarit/teams-phonemanager/commit/84c6f7d1fe22aa9ed03055b53fd1daf8029331c0))
* add loggingservice; add powershell service; add all pages; fix theme; fix text and UI elements; change sidebar; fix settings icon and bottom bar misplacement; design welcome page; improve logging with clipboard functionality ([6a03620](https://github.com/realgarit/teams-phonemanager/commit/6a03620a77dd9e19de8d4c1096bbd46ee7f55443))
* add loggingservice; add powershell service; add all pages; fix theme; fix text and UI elements; change sidebar; fix settings icon and bottom bar misplacement; design welcome page; improve logging with clipboard functionality ([98da089](https://github.com/realgarit/teams-phonemanager/commit/98da08975fc97d758cf5ecc4262768a2c1e2eeb0))
* Add rich Call Queue configuration with greetings, music on hold, and exception handling ([e0a80e8](https://github.com/realgarit/teams-phonemanager/commit/e0a80e83a8092c5dd5f219e9c6daabea52da4de1))
* add variable savestate across views; add M365 page and check/create functionality; patch: improve UI and logging ([03151c6](https://github.com/realgarit/teams-phonemanager/commit/03151c67400227a52cdf13bc3b52089faccc7e12))
* **app:** typed OperationResult replacing string-sniffed PowerShell output ([#60](https://github.com/realgarit/teams-phonemanager/issues/60)) ([afaeec5](https://github.com/realgarit/teams-phonemanager/commit/afaeec53e702eac7e8e7293a5db5935f59026429))
* automate releases for in-app updates ([#91](https://github.com/realgarit/teams-phonemanager/issues/91)) ([dc5a6d3](https://github.com/realgarit/teams-phonemanager/commit/dc5a6d3d0d45bdd4dc20b51387ad350b22830dfd))
* **brand:** T-Pad monogram icon assets ([1bd4604](https://github.com/realgarit/teams-phonemanager/commit/1bd4604d0ffc438289dac9ead4d6df2c1d7a58fa))
* **brand:** T-Pad monogram logo + professional README ([3996734](https://github.com/realgarit/teams-phonemanager/commit/3996734ae263cf626f6870e55bc0ac457c469ee9))
* **brand:** update BrandGradientBrush to T-Pad palette ([64a122c](https://github.com/realgarit/teams-phonemanager/commit/64a122cae54b7d86f3bac8cd4b2c34066ead6de8))
* bundle PowerShell modules to eliminate admin rights and installation dependencies ([c030aa4](https://github.com/realgarit/teams-phonemanager/commit/c030aa4ef774612ac6726d32801160b246f4248a))
* bundle PowerShell modules to eliminate admin rights and installation dependencies ([4e0b849](https://github.com/realgarit/teams-phonemanager/commit/4e0b849807aaa9e26afe2e38b3332d79987ef6a5))
* end-to-end user deliverability (icon, macOS .app + Homebrew, Windows installer, self-contained builds, update check) ([3a18aaf](https://github.com/realgarit/teams-phonemanager/commit/3a18aafa81f9cc7e86fce1f9ad25adfe4c28d8e1))
* Enhance UI styles and layout for improved navigation and readability ([097fe54](https://github.com/realgarit/teams-phonemanager/commit/097fe54131cbfaa8a6a2fb13fba2589cd61b38bc))
* exact-match Auto Attendant by name in attach command ([dfe46af](https://github.com/realgarit/teams-phonemanager/commit/dfe46af3640ccfb281647fcbd23408db658f5b64))
* fully async PowerShell execution with progress and cancellation ([#61](https://github.com/realgarit/teams-phonemanager/issues/61)) ([69272b4](https://github.com/realgarit/teams-phonemanager/commit/69272b44df8dd22e950eaca6ab347d96d1ad0d6f))
* Graph/Teams throttling retry with backoff and pacing foundations ([#62](https://github.com/realgarit/teams-phonemanager/issues/62)) ([96b8ffb](https://github.com/realgarit/teams-phonemanager/commit/96b8ffb5c9bacd7f44a8f92b78bcdd0e8c29330b))
* Implement comprehensive Auto Attendant management functionality ([0a0dc2e](https://github.com/realgarit/teams-phonemanager/commit/0a0dc2e110aad09ca3b9207b547225f8112ce110))
* Implement comprehensive Auto Attendant management functionality ([a662344](https://github.com/realgarit/teams-phonemanager/commit/a6623440ed2412ac0fbd736c66dc7a016e780bc5))
* initial WPF app structure ([b555aed](https://github.com/realgarit/teams-phonemanager/commit/b555aedb6543686101c4632aeec043d5b3663a3b))
* Integrate MSAL for Microsoft Graph authentication, capture PowerShell warning streams, and simplify version bumping script. ([08549eb](https://github.com/realgarit/teams-phonemanager/commit/08549eb6138dea505d4b2586714cd0ad6f9d2d85))
* introduce example fields; distinct locked fields; update dark theme ([edcdceb](https://github.com/realgarit/teams-phonemanager/commit/edcdcebf419893e9ef4f54e49b808618fcdaef8f))
* introduce variables page; fix redundant connection; fix crashes with TimeSpan and DatePicker controls ([37ef6b0](https://github.com/realgarit/teams-phonemanager/commit/37ef6b0c3276731674b52615fe484027652b2854))
* **macos:** stable self-signed identity (tertius pattern); center logo; brand-consistent welcome hero ([da49717](https://github.com/realgarit/teams-phonemanager/commit/da497173b214cc731a4669fbad9f16e01135ce91))
* major codebase refactor applying KISS principle, centralized all hardcoded constants, fixed Microsoft Graph module imports, resolved PowerShell string interpolation issues, reorganized converters from Helpers/ to Converters/ folder, simplified NavigationService, removed redundant PowerShellService wrapper, updated module checking to verify all Graph sub-modules individually instead of meta module, fixed GetStartedViewModel validation logic for new module checks, ensured Graph authentication context persists in persistent runspace ([7a89a1a](https://github.com/realgarit/teams-phonemanager/commit/7a89a1a8f648816b60cc6d847ce3b5e8ddc80cf0))
* Major enhancements to M365 Groups and Call Queues functionality ([a6822c8](https://github.com/realgarit/teams-phonemanager/commit/a6822c80b26363fd37bb75d3639fb449c9e8754c))
* Major enhancements to M365 Groups and Call Queues functionality ([ed7b403](https://github.com/realgarit/teams-phonemanager/commit/ed7b403a1df24c00234845cd90b11c2cef8d7c75))
* major refactoring and modularization of codebase ([eef9979](https://github.com/realgarit/teams-phonemanager/commit/eef9979d2b3cc246f279bf653c909a5dd0a4196e))
* redesign GetStarted view to be more UX friendly ([06675e7](https://github.com/realgarit/teams-phonemanager/commit/06675e766c8ba3588ee95f15ae6b7058631a84ea))
* redesign UI with custom theme, typography, and filled icon system (v3.15.0) ([75e4d09](https://github.com/realgarit/teams-phonemanager/commit/75e4d095daacfb9951236b47683c8a61966b5fa0))
* refactor log viewer to overlay dialog with improved UX and multi-line selection ([47e14b8](https://github.com/realgarit/teams-phonemanager/commit/47e14b86b1bce72c0e094903d9e357dc66a447a3))
* reorganize Variables page into tabs, refactor time selection ComboBox to MVVM ([1412e42](https://github.com/realgarit/teams-phonemanager/commit/1412e429c68d2c06c19e131154ea6321b3a46f67))
* resolve agent names in documentation export and simplify welcome page ([d31d2e6](https://github.com/realgarit/teams-phonemanager/commit/d31d2e6c990eafa2ccc44670600de5e12d07dd1c))
* security hardening, sidebar sync fix, and UI polish (v3.13.0) ([52ea20b](https://github.com/realgarit/teams-phonemanager/commit/52ea20bc6832bb2d81e2dd111d8887026238fc8e))
* typed OperationResult replacing string-sniffed PowerShell output ([#60](https://github.com/realgarit/teams-phonemanager/issues/60)) ([4076300](https://github.com/realgarit/teams-phonemanager/commit/40763001d266aa25d797a47ca247e90c6f61e37c))
* **ux:** add accessible labels and tooltips to list views ([cf6e59c](https://github.com/realgarit/teams-phonemanager/commit/cf6e59c85bc1a3b92c92d2cbf44ef9d82c4bc637))
* **ux:** add accessible labels and tooltips to list views ([f36c68e](https://github.com/realgarit/teams-phonemanager/commit/f36c68e00fc63f2dbe91ebd770467254119e63a8))


### Bug Fixes

* Add debug logging when dialog window is unavailable ([87a1e09](https://github.com/realgarit/teams-phonemanager/commit/87a1e091347ccc182696a836fb35211c4b810b99))
* Add debug logging when dialog window is unavailable ([bfff485](https://github.com/realgarit/teams-phonemanager/commit/bfff48513c6c803676a7d47ade283a3f4f1e8aa6))
* Add missing input sanitization to remaining script builder methods ([06551d7](https://github.com/realgarit/teams-phonemanager/commit/06551d77e4f063aef7c60619125c3a7af2d8a37f))
* add missing license step in CQ script and propagation waits (v3.14.0) ([55c0805](https://github.com/realgarit/teams-phonemanager/commit/55c080589be0a720120613a131cb9201753f00d5))
* add UseDefaultMusicOnHold parameter for default music on hold, add required SharedVoicemail greeting prompts, and fix UI alignment in configuration dialogs ([426f025](https://github.com/realgarit/teams-phonemanager/commit/426f025319787e1ca88b1cb10142b8890ec10a8d))
* add windows publish script ([a789432](https://github.com/realgarit/teams-phonemanager/commit/a789432395a5aeb6ec20df7c57d265e1ee3e7128))
* address security vulnerabilities, architecture issues, and test coverage gaps ([7238513](https://github.com/realgarit/teams-phonemanager/commit/72385136e539654c454aa9b3c0ecf7f8eb84ec24))
* address security vulnerabilities, architecture issues, and test coverage gaps ([1de5de2](https://github.com/realgarit/teams-phonemanager/commit/1de5de235d5d3d43d32725db21a972b7ecdf43ef))
* anchor release-please to v3.21.1 to prevent phantom major bumps ([#105](https://github.com/realgarit/teams-phonemanager/issues/105)) ([e1be303](https://github.com/realgarit/teams-phonemanager/commit/e1be303492176e85231173d4c0dd1ffafbb4eabc))
* **assets:** center banner.svg content within its canvas ([0440e11](https://github.com/realgarit/teams-phonemanager/commit/0440e116532cb9e5f535438703b60cd265a8c6c7))
* attach holiday prefill and PowerShell AA CallFlows update ([30fd622](https://github.com/realgarit/teams-phonemanager/commit/30fd6220ebd20e53bd4ef331044ef59316d6d1a9))
* **brand:** unify sidebar logo to T-Pad mark; center README banner ([764deee](https://github.com/realgarit/teams-phonemanager/commit/764deee59f25c642b17e082c404e0ca44a4f07ad))
* build draft releases from commit ([#96](https://github.com/realgarit/teams-phonemanager/issues/96)) ([a0fe34d](https://github.com/realgarit/teams-phonemanager/commit/a0fe34dde18b6eee6431902c75f896219fe94ac4))
* Critical security and bug fixes ([fc2007b](https://github.com/realgarit/teams-phonemanager/commit/fc2007b4cb92fcb26b3e917a681d75a39e4eefa4))
* Critical security and bug fixes ([53b865e](https://github.com/realgarit/teams-phonemanager/commit/53b865e7ea8065820ab087e32a2cae69aca24938))
* Disable WAM for Graph authentication to resolve 'window handle' error ([ea2d04a](https://github.com/realgarit/teams-phonemanager/commit/ea2d04a9884b1a5c39f68a8b2463b313a91d3db4))
* escape braces for exact-match AA filtering in PS string ([c6554de](https://github.com/realgarit/teams-phonemanager/commit/c6554de5693a5d76be30e678ed7235c5e96a9bbe))
* High severity improvements - async, architecture, memory leak, security ([282853a](https://github.com/realgarit/teams-phonemanager/commit/282853ad50d8ffe42577b0ed5ad0c656ab29b59b))
* High severity improvements - async, architecture, memory leak, security ([b9d94c8](https://github.com/realgarit/teams-phonemanager/commit/b9d94c8c027e64e999916acca3090f41b671014f))
* implement ExecuteCommandWithDetailsAsync on ScreenshotGenerator's stub PowerShell service ([f8ae992](https://github.com/realgarit/teams-phonemanager/commit/f8ae992b39e00778233f0be080adb4e0cb34eb62))
* make release PR creation self-contained ([#92](https://github.com/realgarit/teams-phonemanager/issues/92)) ([f2c548b](https://github.com/realgarit/teams-phonemanager/commit/f2c548bbb67c52ed1905d5b8515e478ec4dceb65))
* move last-release-sha to config file, restore clean manifest ([911e74d](https://github.com/realgarit/teams-phonemanager/commit/911e74da83bbb06db405983f979deb47843edbee))
* **release:** publish Release Please drafts in place ([#99](https://github.com/realgarit/teams-phonemanager/issues/99)) ([a8f26e5](https://github.com/realgarit/teams-phonemanager/commit/a8f26e5b32f2e7cd44fcbbc8045052e994b08f58))
* **release:** strip quarantine in cask postflight; only release on newly created tags ([10fb87c](https://github.com/realgarit/teams-phonemanager/commit/10fb87c0cd0a0c3037e179b17d7fb6b2fb81d27b))
* reliable window handle error fix by setting WAM disabling flags at process startup ([908b44b](https://github.com/realgarit/teams-phonemanager/commit/908b44bb5588d0f952a83480471e6a85356b7ccc))
* Remove redundant git config commands for user name and email in tag creation step ([78400ea](https://github.com/realgarit/teams-phonemanager/commit/78400ea3e0dd2a1471047ef97ed6cfc9ead3e9c8))
* restore execution policy via InitialSessionState to fix module loading (v3.14.1) ([dc21190](https://github.com/realgarit/teams-phonemanager/commit/dc211905a8a35fd75edf90224a6788e18185c681))
* revert phantom 4.0.0 bump and fix CI for 4-digit AssemblyVersion ([#107](https://github.com/realgarit/teams-phonemanager/issues/107)) ([53f2928](https://github.com/realgarit/teams-phonemanager/commit/53f2928d9d5bac57b4a2d359c3335e187fcc9955))
* Set PowerShell ExecutionPolicy to Bypass to allow loading bundled modules ([9da74e4](https://github.com/realgarit/teams-phonemanager/commit/9da74e47a880f93959f9b80c90f952a88ac69af3))
* **sidebar:** use canonical T-Pad app icon for sidebar brand mark ([f1dec11](https://github.com/realgarit/teams-phonemanager/commit/f1dec11250894eb04bc580a3ce801e240449038c))
* sync app.manifest version and strengthen release-please anchor ([0ffe990](https://github.com/realgarit/teams-phonemanager/commit/0ffe990075f460ac7b773b2d587de7abefa8e4ae))
* sync release-please version across all files and fix UI spacing ([780d8dd](https://github.com/realgarit/teams-phonemanager/commit/780d8dd6294fc552e22b8c3f19648f1b4bd796f4))
* sync release-please version across all files and fix UI spacing ([#102](https://github.com/realgarit/teams-phonemanager/issues/102)) ([45125d0](https://github.com/realgarit/teams-phonemanager/commit/45125d04961e0a7e25f66b7a591bb2be4392f340))
* target repository for release validation ([#94](https://github.com/realgarit/teams-phonemanager/issues/94)) ([aa64d6b](https://github.com/realgarit/teams-phonemanager/commit/aa64d6b197357dfe3739d86be254caf12711246e))
* UI alignment issues for Aargau info button and holiday series icons ([f37ac6a](https://github.com/realgarit/teams-phonemanager/commit/f37ac6af022977e659965c16ea46d5faeb5a0938))
* update app manifest version ([b9eb334](https://github.com/realgarit/teams-phonemanager/commit/b9eb33438879c6a016469846d7282c92de0ad164))
* update app manifest version ([6eb3270](https://github.com/realgarit/teams-phonemanager/commit/6eb327024f0157273d31dc4661fc034b4678dd79))
* Update copyright year, correct app.manifest XML version, and refine version bumping script regex. ([1eb03e0](https://github.com/realgarit/teams-phonemanager/commit/1eb03e0eb9aba644b5fd5b5c810676745b603e3f))
* update last-release-sha to current HEAD to prevent phantom major bumps ([43d6c5f](https://github.com/realgarit/teams-phonemanager/commit/43d6c5f82b8f4e9a7c002d85dbf1b87eee7a296d))
* update PowerShell execution policy to RemoteSigned ([d02d2ab](https://github.com/realgarit/teams-phonemanager/commit/d02d2ab157f9a6ced6fed8a84473403edc36006f))
* update to 3.6.1, upgrade `Microsoft.Identity.Client`, and remove old publish scripts. ([badefda](https://github.com/realgarit/teams-phonemanager/commit/badefda928934af94f566c0b79df8bc5afa5134f))
* Update UI version display to 1.14.0 ([a90f9fb](https://github.com/realgarit/teams-phonemanager/commit/a90f9fbf3d6f7eead9785c0b86fbc3b8ae321a71))
* Update UI version display to 1.14.0 ([bf567f4](https://github.com/realgarit/teams-phonemanager/commit/bf567f4d358c84dc20901fc96502206c31a3beea))
* updated project configuration, created publishiing script, updat… ([1152f02](https://github.com/realgarit/teams-phonemanager/commit/1152f026fad5504dd8365df9a8c501c1e9f17c35))
* updated project configuration, created publishiing script, updated documentation ([a861160](https://github.com/realgarit/teams-phonemanager/commit/a8611607e05a20213e93e4c8167bcddd9f556705))
* use release-as to lock version at 3.21.3 and prevent phantom 4.0.0 ([ad00e75](https://github.com/realgarit/teams-phonemanager/commit/ad00e75f9b2db12950814afa37545f8557835843))
* various popups and buttons, start fixing Variables page ([684cd84](https://github.com/realgarit/teams-phonemanager/commit/684cd849b2f0a6410f225bcb9b4e7675a6bba8d4))


### Reverts

* restore prior AA attach method using NameFilter ([61033e0](https://github.com/realgarit/teams-phonemanager/commit/61033e06e35535fff1c323fe0b81f74a5e3a7939))

## [3.21.3](https://github.com/realgarit/teams-phonemanager/compare/v3.21.2...v3.21.3) (2026-07-13)


### Bug Fixes

* anchor release-please to v3.21.1 to prevent phantom major bumps ([#105](https://github.com/realgarit/teams-phonemanager/issues/105)) ([e1be303](https://github.com/realgarit/teams-phonemanager/commit/e1be303492176e85231173d4c0dd1ffafbb4eabc))

## [3.21.2](https://github.com/realgarit/teams-phonemanager/compare/v3.21.1...v3.21.2) (2026-07-13)


### Bug Fixes

* sync release-please version across all files and fix UI spacing ([780d8dd](https://github.com/realgarit/teams-phonemanager/commit/780d8dd6294fc552e22b8c3f19648f1b4bd796f4))
* sync release-please version across all files and fix UI spacing ([#102](https://github.com/realgarit/teams-phonemanager/issues/102)) ([45125d0](https://github.com/realgarit/teams-phonemanager/commit/45125d04961e0a7e25f66b7a591bb2be4392f340))

## [3.21.1](https://github.com/realgarit/teams-phonemanager/compare/v3.21.0...v3.21.1) (2026-07-13)


### Bug Fixes

* **release:** publish Release Please drafts in place ([#99](https://github.com/realgarit/teams-phonemanager/issues/99)) ([a8f26e5](https://github.com/realgarit/teams-phonemanager/commit/a8f26e5b32f2e7cd44fcbbc8045052e994b08f58))

## [3.21.0](https://github.com/realgarit/teams-phonemanager/compare/v3.20.1...v3.21.0) (2026-07-13)


### Features

* automate releases for in-app updates ([#91](https://github.com/realgarit/teams-phonemanager/issues/91)) ([dc5a6d3](https://github.com/realgarit/teams-phonemanager/commit/dc5a6d3d0d45bdd4dc20b51387ad350b22830dfd))


### Bug Fixes

* build draft releases from commit ([#96](https://github.com/realgarit/teams-phonemanager/issues/96)) ([a0fe34d](https://github.com/realgarit/teams-phonemanager/commit/a0fe34dde18b6eee6431902c75f896219fe94ac4))
* make release PR creation self-contained ([#92](https://github.com/realgarit/teams-phonemanager/issues/92)) ([f2c548b](https://github.com/realgarit/teams-phonemanager/commit/f2c548bbb67c52ed1905d5b8515e478ec4dceb65))
* target repository for release validation ([#94](https://github.com/realgarit/teams-phonemanager/issues/94)) ([aa64d6b](https://github.com/realgarit/teams-phonemanager/commit/aa64d6b197357dfe3739d86be254caf12711246e))

## [3.20.1](https://github.com/realgarit/teams-phonemanager/compare/v3.20.0...v3.20.1) (2026-07-13)


### Bug Fixes

* build draft releases from commit ([#96](https://github.com/realgarit/teams-phonemanager/issues/96)) ([a0fe34d](https://github.com/realgarit/teams-phonemanager/commit/a0fe34dde18b6eee6431902c75f896219fe94ac4))

## [3.20.0](https://github.com/realgarit/teams-phonemanager/compare/v3.19.0...v3.20.0) (2026-07-13)


### Features

* automate releases for in-app updates ([#91](https://github.com/realgarit/teams-phonemanager/issues/91)) ([dc5a6d3](https://github.com/realgarit/teams-phonemanager/commit/dc5a6d3d0d45bdd4dc20b51387ad350b22830dfd))


### Bug Fixes

* make release PR creation self-contained ([#92](https://github.com/realgarit/teams-phonemanager/issues/92)) ([f2c548b](https://github.com/realgarit/teams-phonemanager/commit/f2c548bbb67c52ed1905d5b8515e478ec4dceb65))
* target repository for release validation ([#94](https://github.com/realgarit/teams-phonemanager/issues/94)) ([aa64d6b](https://github.com/realgarit/teams-phonemanager/commit/aa64d6b197357dfe3739d86be254caf12711246e))
