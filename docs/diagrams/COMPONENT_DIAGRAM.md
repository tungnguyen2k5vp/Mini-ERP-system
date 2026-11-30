# Components

~~~mermaid
flowchart LR
    Web["React app"] --> API["API"]
    API --> App["Application"]
    API --> Infra["Infrastructure services"]
    Infra --> App
    App --> Domain
    Infra --> Writes["EF Core transactional writes"]
    Infra --> Reads["Typed Dapper and EF Core reads"]
    Writes --> SQL["SQL Server"]
    Reads --> SQL
    Infra --> Assistant["Assistant evidence and optional HTTP adapter"]
    Assistant --> Reads
~~~

[Layer responsibilities](../architecture/ARCHITECTURE.md)
