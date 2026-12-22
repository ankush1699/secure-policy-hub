# 2. One application in layers

**Context.** The business rules need to be easy to test, and one developer has to run the system.

**Options.** Microservices, a single project, or one application split into layers.

**Decision.** One deployable application with Domain, Application, Infrastructure and Api projects. Dependencies point inward, and a test enforces it.

**Trade-off.** More projects than a small app strictly needs. In return the rules can be tested without a web server or database. Parts cannot be scaled separately, which this app does not need.
