from fastapi import FastAPI

app = FastAPI(docs_url=None, redoc_url=None)


@app.get("/")
def root() -> dict[str, str]:
    return {"message": "Bonjour depuis FastAPI"}
