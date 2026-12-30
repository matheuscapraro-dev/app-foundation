import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { Dialog, DialogContent, DialogTitle } from "@foundation/ui/components/dialog";
import { ModelViewer } from "@foundation/ui/composed/model-viewer";
import { isMeasureEscape } from "@foundation/ui/lib/model-escape";

const createModelScene = vi.fn();

// O three.js não roda sem WebGL: a cena é trocada por um dublê, e o que se prova é o componente.
vi.mock("@foundation/ui/composed/model-viewer-scene", () => ({ createModelScene }));

function fakeScene() {
  return {
    data: null,
    summary: "200,00 × 100,00 × 3,00 mm",
    setView: vi.fn(),
    setEdges: vi.fn(),
    setColors: vi.fn(),
    setCut: vi.fn(),
    setXray: vi.fn(),
    axes: vi.fn(() => ({ x: [1, 0, 0], y: [0, 0, -1], z: [0, 1, 0] })),
    pick: vi.fn(),
    setHover: vi.fn(),
    setSelection: vi.fn(),
    describe: vi.fn(),
    measure: vi.fn(),
    project: vi.fn(() => ({ x: 40, y: 40, visible: true })),
    onCameraChange: vi.fn(() => () => {}),
    resize: vi.fn(),
    attach: vi.fn(),
    dispose: vi.fn(),
  };
}

function withWebGL(available: boolean) {
  const original = HTMLCanvasElement.prototype.getContext;
  vi.spyOn(HTMLCanvasElement.prototype, "getContext").mockImplementation(function (
    this: HTMLCanvasElement,
    kind: string,
    ...rest: unknown[]
  ) {
    if (kind === "webgl2" || kind === "webgl") return (available ? {} : null) as never;
    return (original as (...args: unknown[]) => unknown).call(this, kind, ...rest) as never;
  });
}

describe("ModelViewer", () => {
  beforeEach(() => {
    createModelScene.mockReset();
    globalThis.ResizeObserver ??= class {
      observe() {}
      disconnect() {}
      unobserve() {}
    } as unknown as typeof ResizeObserver;
  });
  afterEach(() => vi.restoreAllMocks());

  it("sem WebGL, mostra a imagem da peça e avisa, sem baixar o three.js", () => {
    withWebGL(false);
    const { container } = render(<ModelViewer src="/m.glb" title="suporte.step" poster="/d.svg" />);

    expect(screen.getByText(/Este aparelho não mostra modelos 3D/)).toBeInTheDocument();
    expect(container.querySelector('img[src="/d.svg"]')).not.toBeNull();
    expect(createModelScene).not.toHaveBeenCalled();
  });

  it("carrega, mostra as vistas e passa a escolha para a cena", async () => {
    withWebGL(true);
    const scene = fakeScene();
    createModelScene.mockResolvedValue(scene);
    render(<ModelViewer src="/m.glb" title="suporte.step" poster="/d.svg" />);

    expect(screen.getByRole("status", { name: "Carregando o modelo 3D" })).toBeInTheDocument();
    expect(await screen.findByRole("radiogroup", { name: "Vista da peça" })).toBeInTheDocument();
    expect(createModelScene).toHaveBeenCalledWith(
      expect.any(HTMLElement),
      "/m.glb",
      expect.any(Object),
      expect.any(AbortSignal),
    );
    expect(screen.getByRole("img", { name: "Modelo 3D de suporte.step" })).toBeInTheDocument();

    fireEvent.click(screen.getByRole("radio", { name: "Topo" }));
    expect(scene.setView).toHaveBeenLastCalledWith("top");

    const edges = screen.getByRole("button", { name: "Arestas" });
    expect(edges).toHaveAttribute("aria-pressed", "true");
    fireEvent.click(edges);
    expect(scene.setEdges).toHaveBeenLastCalledWith(false);
    expect(edges).toHaveAttribute("aria-pressed", "false");

    fireEvent.click(screen.getByRole("button", { name: "Enquadrar a peça" }));
    expect(scene.setView).toHaveBeenLastCalledWith("top");
  });

  it("corta, deixa transparente, lista os furos e abre em tela cheia", async () => {
    withWebGL(true);
    const hole = (diameter: number) => ({
      diameter,
      depth: 3,
      through: true,
      axisOrigin: [diameter, 0, 0],
      axisDir: [0, 1, 0],
      faces: [],
    });
    const scene = { ...fakeScene(), data: { holes: [hole(10), hole(6), hole(10)] } };
    scene.describe.mockReturnValue({
      title: "Furo passante",
      value: "Ø 10,00 mm",
      details: [],
      approximate: false,
    });
    createModelScene.mockResolvedValue(scene);
    render(<ModelViewer src="/m.glb" title="chapa.step" />);
    await screen.findByRole("radiogroup", { name: "Vista da peça" });

    fireEvent.click(screen.getByRole("button", { name: "Cortar a peça" }));
    expect(scene.setCut).toHaveBeenLastCalledWith({ axis: "z", fraction: 0.5 });
    fireEvent.click(screen.getByRole("radio", { name: "X" }));
    expect(scene.setCut).toHaveBeenLastCalledWith({ axis: "x", fraction: 0.5 });
    fireEvent.change(screen.getByRole("slider", { name: "Posição do corte" }), { target: { value: "0.25" } });
    expect(scene.setCut).toHaveBeenLastCalledWith({ axis: "x", fraction: 0.25 });
    fireEvent.click(screen.getByRole("button", { name: "Cortar a peça" }));
    expect(scene.setCut).toHaveBeenLastCalledWith(null);

    fireEvent.click(screen.getByRole("button", { name: "Peça transparente" }));
    expect(scene.setXray).toHaveBeenLastCalledWith(true);

    fireEvent.click(screen.getByRole("button", { name: "Lista de furos" }));
    const list = screen.getByRole("region", { name: "Furos da peça" });
    expect(list).toHaveTextContent("3 furos");
    const big = screen.getByRole("button", { name: /Ø 10,00 mm/ });
    expect(big).toHaveTextContent("× 2");
    fireEvent.click(big);
    expect(scene.setSelection).toHaveBeenLastCalledWith([{ kind: "hole", hole: 0, point: [10, 0, 0] }]);
    // De novo no mesmo grupo: o próximo furo igual.
    fireEvent.click(screen.getByRole("button", { name: /Ø 10,00 mm/ }));
    expect(scene.setSelection).toHaveBeenLastCalledWith([{ kind: "hole", hole: 2, point: [10, 0, 0] }]);

    fireEvent.click(screen.getByRole("button", { name: "Tela cheia" }));
    // Uma camada própria por cima da página (fora de janelas e painéis), e a peça vai junto, sem recarregar.
    const dialog = await screen.findByRole("dialog", { name: /tela cheia/ });
    await waitFor(() => expect(scene.attach).toHaveBeenLastCalledWith(dialog.querySelector('[role="img"]')));
    expect(createModelScene).toHaveBeenCalledTimes(1);
    // Esc primeiro limpa a medida; o segundo sai da tela cheia.
    fireEvent.keyDown(document.activeElement ?? document.body, { key: "Escape" });
    expect(screen.getByRole("dialog", { name: /tela cheia/ })).toBeInTheDocument();
    await waitFor(() => expect(scene.setSelection).toHaveBeenLastCalledWith([]));
    fireEvent.keyDown(document.activeElement ?? document.body, { key: "Escape" });
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
  });

  it("clicar mostra a medida; Shift + clique mede entre dois; Esc limpa", async () => {
    withWebGL(true);
    const scene = fakeScene();
    const hole = { kind: "hole", hole: 0, point: [1, 2, 3] };
    const face = { kind: "face", face: 4, point: [4, 5, 6], normal: [1, 0, 0] };
    scene.pick.mockReturnValueOnce(hole).mockReturnValueOnce(face);
    scene.describe.mockReturnValue({
      title: "Furo passante",
      value: "Ø 10,00 mm",
      details: ["Profundidade 3,00 mm"],
      approximate: false,
    });
    scene.measure.mockReturnValue({
      title: "Do eixo até a face",
      value: "30,00 mm",
      details: [],
      approximate: false,
      from: [1, 2, 3],
      to: [4, 5, 6],
    });
    // A cena põe o canvas dentro do visualizador; é nele que o clique conta.
    createModelScene.mockImplementation(async (element: HTMLElement) => {
      element.appendChild(document.createElement("canvas"));
      return scene;
    });
    const { container } = render(<ModelViewer src="/m.glb" title="chapa.step" />);
    await screen.findByRole("radiogroup", { name: "Vista da peça" });
    expect(screen.getByText("200,00 × 100,00 × 3,00 mm")).toBeInTheDocument();

    const canvas = container.querySelector("canvas")!;
    fireEvent.pointerDown(canvas, { clientX: 10, clientY: 10, button: 0 });
    fireEvent.pointerUp(canvas, { clientX: 11, clientY: 10, button: 0 });
    // No cartão e escrito na peça, ao lado do ponto clicado.
    expect(await screen.findAllByText("Ø 10,00 mm")).toHaveLength(2);
    expect(screen.getByText("Furo passante")).toBeInTheDocument();
    expect(scene.setSelection).toHaveBeenLastCalledWith([hole]);

    fireEvent.pointerDown(canvas, { clientX: 50, clientY: 50, button: 0 });
    fireEvent.pointerUp(canvas, { clientX: 50, clientY: 50, button: 0, shiftKey: true });
    // A cota: no cartão e no meio da linha entre os dois.
    expect(await screen.findAllByText("30,00 mm")).toHaveLength(2);
    expect(scene.measure).toHaveBeenCalledWith(hole, face);

    fireEvent.keyDown(window, { key: "Escape" });
    await waitFor(() => expect(screen.queryByText("30,00 mm")).not.toBeInTheDocument());
    expect(scene.setSelection).toHaveBeenLastCalledWith([]);
  });

  it("dentro de uma janela, o Esc limpa a medida (a janela segura a tecla só depois)", async () => {
    withWebGL(true);
    const scene = fakeScene();
    scene.pick.mockReturnValue({ kind: "face", face: 1, point: [0, 0, 0], normal: [0, 0, 1] });
    scene.describe.mockReturnValue({
      title: "Face plana",
      value: "20,00 × 10,00 mm",
      details: [],
      approximate: false,
    });
    createModelScene.mockImplementation(async (element: HTMLElement) => {
      element.appendChild(document.createElement("canvas"));
      return scene;
    });
    const onOpenChange = vi.fn();
    const { baseElement } = render(
      <Dialog open onOpenChange={onOpenChange}>
        <DialogContent>
          <DialogTitle>Peça</DialogTitle>
          <ModelViewer src="/m.glb" title="chapa.step" />
        </DialogContent>
      </Dialog>,
    );
    await screen.findByRole("radiogroup", { name: "Vista da peça" });
    const canvas = baseElement.querySelector("canvas")!;
    fireEvent.pointerDown(canvas, { clientX: 10, clientY: 10, button: 0 });
    fireEvent.pointerUp(canvas, { clientX: 10, clientY: 10, button: 0 });
    expect(await screen.findAllByText("20,00 × 10,00 mm")).not.toHaveLength(0);

    fireEvent.keyDown(document.activeElement ?? document.body, { key: "Escape" });
    await waitFor(() => expect(scene.setSelection).toHaveBeenLastCalledWith([]));
    // A janela recebe o mesmo Esc já marcado: quem a controla sabe que não é para fechar.
    expect(onOpenChange).toHaveBeenCalled();
    for (const [, details] of onOpenChange.mock.calls) expect(isMeasureEscape(details.event)).toBe(true);
  });

  it("no toque, a seleção tem mais folga; com só arestas, o clique pega a reta ou o círculo", async () => {
    withWebGL(true);
    const scene = { ...fakeScene(), data: { holes: [] } };
    createModelScene.mockImplementation(async (element: HTMLElement) => {
      element.appendChild(document.createElement("canvas"));
      return scene;
    });
    const { container } = render(<ModelViewer src="/m.glb" title="chapa.step" />);
    await screen.findByRole("radiogroup", { name: "Vista da peça" });
    expect(screen.getByText(/numa reta, círculo ou face/)).toBeInTheDocument();
    const canvas = container.querySelector("canvas")!;
    fireEvent.pointerDown(canvas, { clientX: 10, clientY: 10, button: 0, pointerType: "touch" });
    fireEvent.pointerUp(canvas, { clientX: 10, clientY: 10, button: 0, pointerType: "touch" });
    expect(scene.pick).toHaveBeenLastCalledWith(10, 10, { touch: true, edges: false });

    fireEvent.click(screen.getByRole("button", { name: /só arestas/ }));
    fireEvent.pointerDown(canvas, { clientX: 20, clientY: 20, button: 0, pointerType: "mouse" });
    fireEvent.pointerUp(canvas, { clientX: 20, clientY: 20, button: 0, pointerType: "mouse" });
    expect(scene.pick).toHaveBeenLastCalledWith(20, 20, { touch: false, edges: true });
  });

  it("modelo sem mapa avisa que as medidas são aproximadas e não oferece só arestas", async () => {
    withWebGL(true);
    createModelScene.mockResolvedValue(fakeScene());
    render(<ModelViewer src="/m.glb" title="chapa.step" />);
    expect(await screen.findByText(/Medidas aproximadas/)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /só arestas/ })).not.toBeInTheDocument();
  });

  it("arrastar gira a peça e não seleciona", async () => {
    withWebGL(true);
    const scene = fakeScene();
    createModelScene.mockImplementation(async (element: HTMLElement) => {
      element.appendChild(document.createElement("canvas"));
      return scene;
    });
    const { container } = render(<ModelViewer src="/m.glb" title="chapa.step" />);
    await screen.findByRole("radiogroup", { name: "Vista da peça" });
    const canvas = container.querySelector("canvas")!;
    fireEvent.pointerDown(canvas, { clientX: 10, clientY: 10, button: 0 });
    fireEvent.pointerUp(canvas, { clientX: 80, clientY: 40, button: 0 });
    expect(scene.pick).not.toHaveBeenCalled();
  });

  it("quando o arquivo não carrega, explica e tenta de novo", async () => {
    withWebGL(true);
    createModelScene.mockRejectedValueOnce(new Error("404")).mockResolvedValueOnce(fakeScene());
    render(<ModelViewer src="/m.glb" title="suporte.step" />);

    expect(await screen.findByText("Não foi possível abrir o modelo")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: /Tentar de novo/ }));

    expect(await screen.findByRole("radiogroup", { name: "Vista da peça" })).toBeInTheDocument();
    expect(createModelScene).toHaveBeenCalledTimes(2);
  });

  it("libera a cena ao sair da tela", async () => {
    withWebGL(true);
    const scene = fakeScene();
    createModelScene.mockResolvedValue(scene);
    const { unmount } = render(<ModelViewer src="/m.glb" title="suporte.step" />);
    await screen.findByRole("radiogroup", { name: "Vista da peça" });

    unmount();
    await waitFor(() => expect(scene.dispose).toHaveBeenCalled());
  });
});
