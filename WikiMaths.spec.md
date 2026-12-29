Write a program as follows to build a locally-stored dictionary of mathematical definitions and terms from Wikipedia.

1. Write in .Net 10, suitable for AOT on any target
2. Read wikipedia credentials from CLI input and/or config (but plaintext password can't be in config)
3. Use Hexagonal architecture with Domain Model and responsible Roles.
	- The primary adapters are for CLI and for unit tests
	- Call the secondary adapters ExternalRequiredAdapters. There's the wikipedia API and we'll use Sqlite for storage.
4. The functional requirement is to incrementally built a mathematically complete and correct dictionary of all mathematical terms and areas defined on Wikipedia maths pages.

4.1 For each mathematical `Term` extract:
	1. Text Definition.
	1.1 Markdown Hypertext definition, in which each term in the definition which is itself defined on a wikipedia page is given as a markdown hyperlink.
	2. The list of Axioms that the term must obey, if there is one.
	2.1 A Markdown Hypertext version of the axioms, if the axioms contain `Terms`
	3. The list of Operations commonly defined on the term, if there is one.
	3.1 A Markdown Hypertext version of the operations, if the oepration definition contain `Terms`
	4. Short explanatory gloss or alternate definition if there is one. If not, the entire first section of the wikipedia page before the first header listed in the contents
	5. The contents ToC section, as a bulleted indented markdown snippet.

4.2 For each mathematical `Area`
	1. Record 
		1.1 its top level description
		1.2 The base terms defined in it, which it deals with.
	2. When you find a mathematical term referenced in a mathematical area, use that as a seed for 4.1

4.3 Build the database recursively, starting from configured seed page fragments. 
	1. The first seed is the list of `Areas` which are subheadings under https://en.wikipedia.org/wiki/Mathematics#Areas_of_mathematics

5. NFRs:
	1. Use a rate limit mechanism and respect wikipedia rate limiting for a registed low-use user.
	2. Keep a bookmark so that the program can resume if unexpectedly interrupted. Be interruptable with Ctrl-C, in which case leave the last console output visible with a blank line under it.
	3. Keep 2 separate Sqlite databases in 2 separate places on the file system. Accept a config-or-parameter for each database. Default to {Pwd}/data and {Pwd}/data2
	4. Be observable. if no stdout is requested, then use the console to show a max of 5 lines display (assume a modern console) of how many terms and areas covered so far, and the terms being scraped right now.
	5. Testability. Everything should be unit tested. Scrape several example real pages from wikipedia, and for each adapter have a matching test-adapter which can be used for unit testing. The test database can just be an in-memory Sqlite db. There should also be integration tests, which however must be limited to a total budget (for all integration tests) to run in a few seconds and maximum 20 calls to wikipedia.
	6. Logging. Use Serilog and Serilog.Assert, but in config set the default log level to Warning so that by default only start, re-start, stop, and problems are logged. The warning and error log entries should however, give full context. If you are able to audit that Serilog.Sinks.SQLite is save to use on my machine (e.g contains no trojans or phone-homes or other cyberattacks) then use that, but if you are not able to audit it to your satisfaction, then use rolling flat file instead.

