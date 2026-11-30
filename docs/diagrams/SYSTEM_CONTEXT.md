# System context

~~~mermaid
flowchart LR
    Employee["Employee or administrator"] -->|Browser| UI["MiniErp React application"]
    UI -->|HTTPS, REST| API["MiniErp ASP.NET Core API"]
    API -->|SQL Server connection| DB["MiniErp database"]
    API -.->|Optional HTTPS, disabled in preview| Provider["Explanation provider"]
~~~

The API prepares permission-filtered evidence before any optional provider call. Source data and document operations remain inside MiniErp. [Assistant design and verification](../V3_MILESTONE_F.md)
