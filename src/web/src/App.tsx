import { useEffect, useState } from 'react';
import {
  createOrder,
  fetchProducts,
  fetchStatus,
  Product,
  RouteMode,
  StranglerStatus,
  updatePrice,
  updateStranglerConfig
} from './api';

const MODES: RouteMode[] = ['LegacyOnly', 'ShadowCompare', 'ModernPrimary', 'ModernOnly'];

export function App() {
  const [products, setProducts] = useState<Product[]>([]);
  const [source, setSource] = useState<string>('-');
  const [status, setStatus] = useState<StranglerStatus | null>(null);
  const [priceDrafts, setPriceDrafts] = useState<Record<string, string>>({});
  const [feedback, setFeedback] = useState<string>('');

  async function refresh() {
    const [catalogRes, statusRes] = await Promise.all([fetchProducts(), fetchStatus()]);
    setProducts(catalogRes.products);
    setSource(catalogRes.source);
    setStatus(statusRes);
    setPriceDrafts((prev) => {
      const next = { ...prev };
      for (const p of catalogRes.products) {
        if (!(p.sku in next)) next[p.sku] = p.price.toFixed(2);
      }
      return next;
    });
  }

  useEffect(() => {
    refresh().catch((err: unknown) => setFeedback(String(err)));
  }, []);

  async function handlePriceSave(sku: string) {
    const parsed = Number(priceDrafts[sku]);
    if (!Number.isFinite(parsed) || parsed <= 0) {
      setFeedback('Informe um preço válido.');
      return;
    }
    const res = await updatePrice(sku, parsed);
    setFeedback(`Preço de ${sku} atualizado via [${res.source}] para R$ ${res.product.price.toFixed(2)}.`);
    await refresh();
  }

  async function handleQuickOrder(sku: string) {
    const res = await createOrder(sku, 1, 'Cliente Vitrine Aurora');
    setFeedback(`Pedido ${res.orderId} criado via [${res.source}] para ${sku}.`);
    await refresh();
  }

  async function handleModeChange(field: 'catalogReadMode' | 'priceUpdateMode' | 'orderCreateMode', value: RouteMode) {
    await updateStranglerConfig({ [field]: value });
    setFeedback(`Rota ${field} alterada para ${value}.`);
    await refresh();
  }

  async function handleToggleRollback() {
    if (!status) return;
    const next = !status.config.forceLegacyRollback;
    await updateStranglerConfig({ forceLegacyRollback: next });
    setFeedback(next ? 'ROLLBACK DE EMERGÊNCIA ATIVADO (100% Legado).' : 'Rollback desativado.');
    await refresh();
  }

  return (
    <main className="container">
      <header className="header">
        <div>
          <h1>Varejo Aurora — Strangler Fig</h1>
          <p className="subtitle">Modernização gradual de Catálogo, Preços e Pedidos (.NET Framework 4.8 → .NET 10)</p>
        </div>
        <button className="btn" onClick={() => refresh()}>Atualizar Dados</button>
      </header>

      {feedback && <div className="banner">{feedback}</div>}

      {status && (
        <section className="grid">
          <div className="card">
            <h2>Controle de Roteamento (Feature Flags)</h2>
            <div className="controls">
              <label>
                Leitura de Catálogo:
                <select
                  value={status.config.catalogReadMode}
                  onChange={(e) => handleModeChange('catalogReadMode', e.target.value as RouteMode)}
                >
                  {MODES.map((m) => <option key={m} value={m}>{m}</option>)}
                </select>
              </label>

              <label>
                Atualização de Preço:
                <select
                  value={status.config.priceUpdateMode}
                  onChange={(e) => handleModeChange('priceUpdateMode', e.target.value as RouteMode)}
                >
                  {MODES.filter((m) => m !== 'ShadowCompare').map((m) => <option key={m} value={m}>{m}</option>)}
                </select>
              </label>

              <label>
                Criação de Pedido:
                <select
                  value={status.config.orderCreateMode}
                  onChange={(e) => handleModeChange('orderCreateMode', e.target.value as RouteMode)}
                >
                  {MODES.filter((m) => m !== 'ShadowCompare').map((m) => <option key={m} value={m}>{m}</option>)}
                </select>
              </label>

              <button
                className={status.config.forceLegacyRollback ? 'btn danger' : 'btn warn'}
                onClick={handleToggleRollback}
              >
                {status.config.forceLegacyRollback ? 'Rollback Ativo — Clique para Restaurar' : 'Acionar Rollback Legado'}
              </button>
            </div>
          </div>

          <div className="card">
            <h2>Observabilidade e Divergências (OpenTelemetry)</h2>
            <div className="metrics">
              <div><span>Total Roteado</span><strong>{status.metrics.totalRouted}</strong></div>
              <div><span>Legado</span><strong>{status.metrics.legacyRouted}</strong></div>
              <div><span>Moderno</span><strong>{status.metrics.modernRouted}</strong></div>
              <div><span>Shadow Matches</span><strong>{status.metrics.shadowMatches}</strong></div>
              <div><span>Divergências</span><strong className="alert">{status.metrics.shadowDivergences}</strong></div>
              <div><span>Rollbacks</span><strong>{status.metrics.rollbacksTriggered}</strong></div>
            </div>
          </div>
        </section>
      )}

      <section className="card">
        <div className="table-header">
          <h2>Catálogo de Produtos</h2>
          <span className="badge">Origem atual: {source}</span>
        </div>
        <table>
          <thead>
            <tr>
              <th>SKU</th>
              <th>Produto</th>
              <th>Categoria</th>
              <th>Estoque</th>
              <th>Preço (R$)</th>
              <th>Ações</th>
            </tr>
          </thead>
          <tbody>
            {products.map((p) => (
              <tr key={p.sku}>
                <td><code>{p.sku}</code></td>
                <td>{p.name}</td>
                <td>{p.category}</td>
                <td>{p.stock}</td>
                <td>
                  <input
                    type="number"
                    step="0.01"
                    value={priceDrafts[p.sku] ?? p.price.toFixed(2)}
                    onChange={(e) => setPriceDrafts((prev) => ({ ...prev, [p.sku]: e.target.value }))}
                  />
                </td>
                <td className="actions">
                  <button className="btn small" onClick={() => handlePriceSave(p.sku)}>Salvar Preço</button>
                  <button className="btn small secondary" onClick={() => handleQuickOrder(p.sku)}>Comprar (1x)</button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </section>

      {status && status.metrics.recentComparisons.length > 0 && (
        <section className="card">
          <h2>Últimas Comparações Paralelas (Shadow)</h2>
          <ul className="shadow-list">
            {status.metrics.recentComparisons.slice(0, 5).map((r, idx) => (
              <li key={idx} className={r.hasDivergence ? 'diff' : 'ok'}>
                <strong>{r.operation}</strong> ({new Date(r.timestampUtc).toLocaleTimeString()}):{' '}
                {r.hasDivergence
                  ? r.divergences.map((d) => `${d.sku}.${d.field}: legado=${d.legacyValue} vs moderno=${d.modernValue}`).join(' | ')
                  : 'Paridade 100% confirmada'}
              </li>
            ))}
          </ul>
        </section>
      )}
    </main>
  );
}
