Copia limpia del enlatado (sin aprendizaje). Se re-sincroniza desde ../EcommercewebYnetcore cuando su cadena termine:
robocopy ..\EcommercewebYnetcore . /E /XD .git bin obj logs learning secrets .agentes\learning* /XF claude.md CLAUDE.md learning_state.json learn_*.py fix_learning_agents.py restore_agents.py verify*agents.ps1 .env
Luego: dotnet build + dotnet test. La copia del 14/12 quedó a mitad de p7d (no compila: Variante.SucursalId).
