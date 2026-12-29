Review the contents of the sqlite database the code has generated. You can see a clear problem is that the term table, instead of containing just well-defined mathematical terms (objects), contains a mishmash of things reachable on wikipedia.

So, review the following plan and see if you think it is good, or can be improved. 

- Is anything wrong with the suggested taxonomy?
- Is the approach of using a local NN classifier good? (Should a local up to 16GB model should suffice for this task?)
- Are you able to add the NN classifier as a new external required dependency?
- Can you call it from .Net? Review options for how to run or call local LLMs from Net. (If necessary, even consider porting llm.cpp to .Net, but if there's already a better solution for running models for huggingface or similar repo from .Net then see if that is better)

If you can improve the plan, do so. Then, implement it.

## The Plan: revise the design as follows.

Let's subclass the domain object `Term` into
- Object
	These are the mathematical nouns, e.g. set, number, ring, field, etc.
- Property
	These are the mathematical adjectives, e.g. open, closed, analytic, continuous, etc.
- Relationship
	These are things like orderings, equality,. Presumably they are always functions from objects to truth value
- Theorems
	These are about mathematical terms.

All of these subclasses will still have a name, definition, marked-up definition, etc.

Let's add `Person`, `Publication`, `OtherTopic`, ad `Irrelevancy` to our domain.

We need to accurately classify each page we reach as being one of these: One of the mathematical terms, or an `Area` or a `Person`, `Publication`, `OtherTopic`, ad `Irrelevancy`
Whenever we reach an irrevelancy we halt the recursion, and record it so that we don't retrieve it again.
Whenever we reach `OtherTopic` we also halt the recursion (but make this a config setting) but still record the topic as of mathematical interest. This will include vague or historical areas of interest like Babylonian Mathematics, rigour in mathematics, etc.
Whenever we reach a Person, we will attempt to record any other domain object that they relate to.

We will want to use a locally runnably AI classifier (maybe gliclass like fastino/gliner2-large-v1?) to decide what kind of thin a wikipedia page is about.

That way, we should get a more accurate dictionary.

Empty the database and start over using this revised domain model and approach.

