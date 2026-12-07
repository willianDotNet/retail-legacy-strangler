export type RouteMode = 'LegacyOnly' | 'ShadowCompare' | 'ModernPrimary' | 'ModernOnly';

export interface Product {
  sku: string;
  name: string;
  category: string;
  price: number;
  stock: number;
  active: boolean;
}

export interface DivergenceDetail {
  sku: string;
  field: string;
  legacyValue: string;
  modernValue: string;
}

export interface ShadowComparisonReport {
  timestampUtc: string;
  operation: string;
  hasDivergence: boolean;
  divergences: DivergenceDetail[];
}

export interface StranglerStatus {
  config: {
    catalogReadMode: RouteMode;
    priceUpdateMode: RouteMode;
    orderCreateMode: RouteMode;
    forceLegacyRollback: boolean;
  };
  metrics: {
    totalRouted: number;
    legacyRouted: number;
    modernRouted: number;
    shadowMatches: number;
    shadowDivergences: number;
    rollbacksTriggered: number;
    recentComparisons: ShadowComparisonReport[];
  };
}

export async function fetchProducts(): Promise<{ products: Product[]; source: string; divergence: string | null }> {
  const res = await fetch('/api/catalog/products');
  if (!res.ok) throw new Error('Falha ao carregar catálogo');
  const products = (await res.json()) as Product[];
  return {
    products,
    source: res.headers.get('X-Strangler-Source') ?? 'unknown',
    divergence: res.headers.get('X-Strangler-Divergence')
  };
}

export async function updatePrice(sku: string, price: number): Promise<{ product: Product; source: string }> {
  const res = await fetch(`/api/catalog/products/${encodeURIComponent(sku)}/price`, {
    method: 'PATCH',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ price })
  });
  if (!res.ok) throw new Error('Falha ao atualizar preço');
  return {
    product: (await res.json()) as Product,
    source: res.headers.get('X-Strangler-Source') ?? 'unknown'
  };
}

export async function createOrder(sku: string, quantity: number, customerName: string): Promise<{ orderId: string; source: string }> {
  const res = await fetch('/api/orders', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ sku, quantity, customerName })
  });
  if (!res.ok) throw new Error('Falha ao criar pedido');
  const data = (await res.json()) as { orderId: string };
  return {
    orderId: data.orderId,
    source: res.headers.get('X-Strangler-Source') ?? 'unknown'
  };
}

export async function fetchStatus(): Promise<StranglerStatus> {
  const res = await fetch('/api/strangler/status');
  if (!res.ok) throw new Error('Falha ao obter status do StranglerProxy');
  return (await res.json()) as StranglerStatus;
}

export async function updateStranglerConfig(payload: Partial<StranglerStatus['config']>): Promise<void> {
  const res = await fetch('/api/strangler/config', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload)
  });
  if (!res.ok) throw new Error('Falha ao atualizar configuração');
}
