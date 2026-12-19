using UnityEngine;
using UnityEngine.SceneManagement;

public class TecladoAnimais : MonoBehaviour
{
    static readonly string[] ambientes = { "Aquario", "Jardin", "Cerrado" };

    void Update()
    {
        // Não mexe nos animais enquanto o menu de configurações estiver aberto
        if (MenuConfiguracoes.Aberto) return;

        // Nem enquanto houver um diálogo aberto (criar/renomear cena, escolher arquivo...):
        // senão digitar "x" ou "c" num nome trocaria de cena.
        if (UIFabrica.ModaisAbertos > 0) return;

        // No editor de cena, Z/X/C trocariam de cena e perderiam o que não foi salvo.
        bool editando = SessaoCena.EmCenaPersonalizada && SessaoCena.ModoAtual == SessaoCena.Modo.Editar;

        int a = Teclas.AmbienteApertado();
        if (!editando && a >= 0 && (ConsentimentoCamera.Respondido || Application.isEditor)
            && SceneManager.GetActiveScene().name != ambientes[a])
        {
            SessaoCena.AbrirFixa(ambientes[a]); // limpa qualquer cena personalizada pendente
            return;
        }

        int d = Teclas.DigitoApertado();
        if (d < 0) return;

        if (d == 0)
            ContagemAnimais.Definir(ContagemAnimais.Valor == 0 ? 10 : 0);
        else
            ContagemAnimais.Definir(d);
    }
}
