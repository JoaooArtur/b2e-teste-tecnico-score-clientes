import http from 'k6/http';
import exec from 'k6/execution';
import { check, fail, sleep } from 'k6';

const BASE = __ENV.BASE || 'http://localhost:8080';
const URL = `${BASE}/api/clientes`;
const VUS = Number(__ENV.VUS || 20);
const DURACAO = Number(__ENV.DURACAO || 10);
const CLIENTES = 5000;

const LIMITE_P99_MS = { buscar: 50, pagina: 50, filtrar: 200, cadastrar: 100, atualizar: 100 };
const operacoes = Object.keys(LIMITE_P99_MS);

export const options = {
  scenarios: Object.fromEntries(operacoes.map((nome, i) => [nome, {
    executor: 'constant-vus',
    exec: nome,
    vus: VUS,
    duration: `${DURACAO}s`,
    startTime: `${i * (DURACAO + 1)}s`,
    gracefulStop: '1s',
  }])),
  thresholds: {
    checks: ['rate==1'],
    ...Object.fromEntries(operacoes.map((nome) => [`http_req_duration{operacao:${nome}}`, [`p(99)<${LIMITE_P99_MS[nome]}`]])),
  },
  summaryTrendStats: ['med', 'p(95)', 'p(99)', 'max'],
  setupTimeout: '120s',
};

function cpf(numero) {
  let digitos = String(numero).padStart(9, '0');
  for (let volta = 0; volta < 2; volta++) {
    const soma = [...digitos].reduce((total, d, i) => total + Number(d) * (digitos.length + 1 - i), 0);
    digitos += soma % 11 < 2 ? 0 : 11 - (soma % 11);
  }
  return digitos;
}

const dados = (extra) => JSON.stringify({
  nome: `Cliente ${Math.random()}`,
  email: 'carga@exemplo.com',
  dataNascimento: '1985-03-20',
  telefone: { ddd: '11', numero: '987654321' },
  endereco: { logradouro: 'Av. Paulista', numero: '1000', cep: '01310100', uf: 'SP' },
  rendaAnual: [30000, 85000, 150000][Math.floor(Math.random() * 3)],
  ...extra,
});

const parametros = (operacao) => ({ headers: { 'Content-Type': 'application/json' }, tags: { operacao } });
const clienteAleatorio = () => cpf(1 + Math.floor(Math.random() * CLIENTES));

export function setup() {
  for (let i = 0; http.get(URL.replace('/api/clientes', '/health')).status !== 200; i++) {
    if (i === 60) fail('A API não ficou disponível.');
    sleep(0.5);
  }

  for (let inicio = 1; inicio <= CLIENTES; inicio += 100) {
    const lote = Array.from({ length: 100 }, (_, i) => ['POST', URL, dados({ cpf: cpf(inicio + i) }), parametros('preparo')]);
    if (http.batch(lote).some((r) => r.status !== 201)) fail('Falha ao preparar os clientes.');
  }
}

export function buscar() {
  check(http.get(`${URL}/${clienteAleatorio()}`, parametros('buscar')), { 'buscar: 200': (r) => r.status === 200 });
}

// Cada usuário virtual percorre a lista seguindo o cabeçalho Link e recomeça quando ela acaba.
const proximaPagina = {};
function percorrer(operacao, inicio) {
  const resposta = http.get(proximaPagina[operacao] || inicio, parametros(operacao));
  const link = resposta.headers.Link;
  proximaPagina[operacao] = link && BASE + link.slice(1, link.indexOf('>'));
  check(resposta, { [`${operacao}: 200`]: (r) => r.status === 200 });
}

export function pagina() {
  percorrer('pagina', `${URL}?tamanho=50`);
}

export function filtrar() {
  percorrer('filtrar', `${URL}?tamanho=50&classificacao=REGULAR&uf=SP`);
}

export function cadastrar() {
  const novo = cpf(100000 + exec.scenario.iterationInTest);
  check(http.post(URL, dados({ cpf: novo }), parametros('cadastrar')), { 'cadastrar: 201': (r) => r.status === 201 });
}

export function atualizar() {
  check(http.put(`${URL}/${clienteAleatorio()}`, dados(), parametros('atualizar')), { 'atualizar: 200': (r) => r.status === 200 });
}
