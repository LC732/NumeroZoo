// [NumeroZoo:repassador]
// Gerado por NumeroZoo > Configurar cenas personalizadas.
// O código original está em BackupMigracao/FishManager.cs.txt
// Mantido só para quem ainda chama FishManager.SetQuantidade(n): repassa para o GerenciadorCriaturas do mesmo objeto.
public class FishManager : UnityEngine.MonoBehaviour
{
    [UnityEngine.SerializeField] private GerenciadorCriaturas gerenciador;

    private void Awake() => Buscar();

    public void SetQuantidade(int quantidade)
    {
        Buscar();
        if (gerenciador != null) gerenciador.SetQuantidade(quantidade);
    }

    private void Buscar()
    {
        if (gerenciador == null) gerenciador = GetComponent<GerenciadorCriaturas>();
    }
}
