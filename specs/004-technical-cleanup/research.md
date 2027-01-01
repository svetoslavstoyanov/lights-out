# Research

## Controllers
- **Decision**: `[ApiController]` controllers, decided by the human. Replaces the Minimal API decision of 001.
- **Notes**: its automatic 400 is replaced, so that error codes stay. [Web APIs](https://learn.microsoft.com/en-us/aspnet/core/web-api/?view=aspnetcore-10.0)

## Validation
- **Decision**: FluentValidation 12.2.0, called from our own asynchronous action filter.
- **Reason**: its automatic MVC validation is no longer supported and cannot run asynchronous rules. The documentation recommends calling validators yourself. [ASP.NET integration](https://docs.fluentvalidation.net/en/latest/aspnet.html), [package](https://www.nuget.org/packages/FluentValidation), [filters](https://learn.microsoft.com/en-us/aspnet/core/mvc/controllers/filters?view=aspnetcore-10.0)
- **Rejected**: a third-party auto-validation package (one more dependency for a few lines); a piece that copies rules into the description (the human chose handwritten rules for now).

## Published description
- **Decision**: `[EndpointName]`, `[EndpointSummary]`, `[EndpointDescription]`, `[Tags]`, `[ProducesResponseType]`, plus the existing transformers. [OpenAPI metadata](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/include-metadata?view=aspnetcore-10.0)

## Structure tests
- **Decision**: ArchUnitNET 0.13.5. [Package](https://www.nuget.org/packages/TngTech.ArchUnitNET)
- **Rejected**: NetArchTest, last released in 2021 ([package](https://www.nuget.org/packages/NetArchTest.Rules)); separate projects, which the human did not choose.

## Faster checks
- **Decision**: split the browser job in two with Playwright's `--shard`; run the tooling tests only when their files change; trim tests. [Sharding](https://playwright.dev/docs/test-sharding)
- **Reason**: tooling takes about 26 minutes and browser about 14. The slowest remaining job today is `api`, about 6.
- **Not sure**: how even the two browser parts are. Measured on the first run.
