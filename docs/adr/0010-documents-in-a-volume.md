# 10. Documents are files in a private volume

**Context.** Customers upload photos and invoices. The files are untrusted and belong to one claim.

**Options.**

1. In the database. One backup and one transaction, but the database grows quickly.
2. In a directory the web server publishes. Simple, but anyone with the address can read them.
3. In a private directory, read only through the API.
4. In cloud object storage. The usual choice in production, but it needs an account.

**Decision.** Option 3, behind the interface `IDocumentStore`, so that option 4 can replace it later. Files get random names. The API checks ownership before every download.

**Trade-off.** Files and database are two systems. The file is written first and deleted if the database refuses the record. A crash at that moment can leave a file nobody refers to. Several API instances would need shared storage.
