// Estruturas do modelo (o que foi lido do cartridge) e das visões (o que vai ser desenhado).
using System;
using System.Collections.Generic;
using System.Linq;

namespace OsmFluxos
{
    /// Dicionário que guarda a ordem de inserção.
    public class Ordem<T>
    {
        readonly Dictionary<string, T> d = new Dictionary<string, T>();
        readonly List<string> chaves = new List<string>();
        public int Count { get { return chaves.Count; } }
        public IEnumerable<string> Keys { get { return chaves; } }
        public IEnumerable<T> Values { get { return chaves.Select(k => d[k]); } }
        public bool Contains(string k) { return k != null && d.ContainsKey(k); }
        public T this[string k]
        {
            get { return d[k]; }
            set { if (!d.ContainsKey(k)) chaves.Add(k); d[k] = value; }
        }
        public T Get(string k) { T v; return k != null && d.TryGetValue(k, out v) ? v : default(T); }
        public bool Remove(string k) { chaves.Remove(k); return d.Remove(k); }
        public void PrimeiroLugar(string k) { if (chaves.Remove(k)) chaves.Insert(0, k); }
        public IEnumerable<KeyValuePair<string, T>> Itens { get { return chaves.Select(k => new KeyValuePair<string, T>(k, d[k])); } }
    }

    /// Lista de detalhes (chave/valor) na ordem em que foram achados.
    public class Detalhes : List<KeyValuePair<string, string>>
    {
        public string Get(string k) { foreach (var kv in this) if (kv.Key == k) return kv.Value; return null; }
        public void Set(string k, string v)
        {
            for (int i = 0; i < Count; i++) if (this[i].Key == k) { this[i] = new KeyValuePair<string, string>(k, v); return; }
            Add(new KeyValuePair<string, string>(k, v));
        }
        public void SetSeVazio(string k, string v) { if (Get(k) == null) Add(new KeyValuePair<string, string>(k, v)); }
        public Detalhes Copia() { var c = new Detalhes(); c.AddRange(this); return c; }
    }

    public class Dep
    {
        public string Origem, Destino, Tipo;
        public string Produto;   // pattern de origem quando a dependência vem de outro pattern (from/product)
        public bool Igual(Dep o) { return o.Origem == Origem && o.Destino == Destino && o.Tipo == Tipo && o.Produto == Produto; }
    }

    // ---------------------------------------------------------------- modelo

    public class NoProc { public string Rotulo, Tipo, Ref; public Detalhes Detalhes; }
    public class ArestaProc { public string Origem, Destino, Rotulo; }

    public class Processo
    {
        public string Origem, Inicio, Descricao;
        public Ordem<NoProc> Nos = new Ordem<NoProc>();
        public List<ArestaProc> Arestas = new List<ArestaProc>();
        public Detalhes Detalhes;
    }

    public class Tarefa { public string Tipo, Origem, Subprocesso; public Detalhes Detalhes; }

    /// Fila JMS usada pela automação de uma task (Sentido: "envia", "resposta" ou "recebe").
    public class Fila
    {
        public string Sentido, Nome, Variavel;
        public string Seta { get { return Sentido == "envia" ? "→" : Sentido == "resposta" ? "↩" : "←"; } }
        public string Texto { get { return Seta + " " + Nome; } }
    }

    public class BlocoModo
    {
        public List<string> Componentes = new List<string>();
        public List<Dep> Deps = new List<Dep>();
        public void AddDep(Dep d) { if (!Deps.Any(x => x.Igual(d))) Deps.Add(d); }
        public void AddComp(string c) { if (!Componentes.Contains(c)) Componentes.Add(c); }
    }

    public class Padrao
    {
        public string Origem, Base;
        public Ordem<BlocoModo> Modos = new Ordem<BlocoModo>();
        public Detalhes Detalhes;
        public BlocoModo Bloco(string m) { var b = Modos.Get(m); if (b == null) { b = new BlocoModo(); Modos[m] = b; } return b; }
        public int Tamanho { get { return Modos.Values.Sum(b => b.Componentes.Count + b.Deps.Count); } }
    }

    public class Componente { public string Tipo = "funcao", Processo, Origem; public bool Inferido; public Detalhes Detalhes = new Detalhes(); }

    public class Modelo
    {
        public Ordem<Processo> Processos = new Ordem<Processo>();
        public Dictionary<string, Tarefa> Tarefas = new Dictionary<string, Tarefa>();
        public Dictionary<string, List<Fila>> Filas = new Dictionary<string, List<Fila>>(StringComparer.OrdinalIgnoreCase);
        public Ordem<Padrao> Padroes = new Ordem<Padrao>();
        public Ordem<Componente> Componentes = new Ordem<Componente>();
        public Ordem<string> Produtos = new Ordem<string>();
        public List<string> Modos = new List<string>();
        public List<Dep> DepsSoltas = new List<Dep>();
        public List<string> Avisos = new List<string>();
    }

    // ---------------------------------------------------------------- visões

    public class No
    {
        public string Id, Rotulo, Tipo, Link;
        public Detalhes Detalhes = new Detalhes();
        public List<string> Extras = new List<string>();   // linhas menores dentro da caixa (ex.: filas da task)
    }

    public class Aresta { public string Origem, Destino, Rotulo = "", Estilo = ""; }

    public class Fluxo { public int Nivel; public string Nome, Descricao; }

    public class Funcao
    {
        public string Chave, Nome, Processo, Tipo = "funcao", Link, Produto;
        public int Passo, Coluna;
        public bool Inferido, Externo;
        public Detalhes Detalhes;
        public List<Fluxo> Fluxos = new List<Fluxo>();
        public List<string> ExtItens = new List<string>();   // "Pattern › Function" (caixa de dependências de outros patterns)
    }

    public class Composta
    {
        public List<Funcao> Funcoes = new List<Funcao>();
        public List<Dep> Deps = new List<Dep>();
    }

    public class Visao
    {
        public string Id, Titulo, Grupo, Direcao, Descricao, Modo, Padrao;
        public Ordem<No> Nos = new Ordem<No>();
        public List<Aresta> Arestas = new List<Aresta>();
        public Composta Composta;

        public Visao(string id, string titulo, string grupo, string direcao = "TB", string descricao = "")
        { Id = id; Titulo = titulo; Grupo = grupo; Direcao = direcao; Descricao = descricao; }

        public No AddNo(string id, string rotulo, string tipo, Detalhes det = null, string link = null)
        {
            if (!Nos.Contains(id)) Nos[id] = new No { Id = id, Rotulo = rotulo, Tipo = tipo, Detalhes = det ?? new Detalhes(), Link = link };
            return Nos[id];
        }

        public void Ligar(string origem, string destino, string rotulo = "", string estilo = "")
        {
            rotulo = rotulo ?? "";
            if (Arestas.Any(a => a.Origem == origem && a.Destino == destino && a.Rotulo == rotulo)) return;
            Arestas.Add(new Aresta { Origem = origem, Destino = destino, Rotulo = rotulo, Estilo = estilo });
        }

        public IEnumerable<string> Links()
        {
            foreach (var n in Nos.Values) if (n.Link != null) yield return n.Link;
            if (Composta != null)
                foreach (var f in Composta.Funcoes)
                {
                    if (f.Link != null) yield return f.Link;
                    foreach (var fl in f.Fluxos) yield return "processo:" + fl.Nome;
                }
        }

        public bool Vazia { get { return Nos.Count == 0 && Composta == null; } }
    }
}
