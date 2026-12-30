import { describe, expect, it } from "vitest";
import { ApiError } from "@foundation/app-shell/http/errors";
import { toFormErrors } from "./form";

const values = { name: "", email: "", phone: "" };

const validationError = (errors: Record<string, string[]>) =>
  new ApiError(400, { code: "validation.failed", detail: "Um ou mais campos são inválidos.", errors });

describe("toFormErrors", () => {
  it("leva cada erro da API para o campo de mesmo nome", () => {
    const result = toFormErrors(validationError({ phone: ["Telefone inválido."] }), values);

    expect(result).toEqual({ fields: { phone: "Telefone inválido." } });
  });

  it("junta as mensagens de um mesmo campo", () => {
    const error = validationError({ name: ["Informe o nome.", "Use no máximo 200 caracteres."] });

    expect(toFormErrors(error, values).fields.name).toBe("Informe o nome. Use no máximo 200 caracteres.");
  });

  it("erro de campo que o formulário não tem vira erro geral, para não sumir", () => {
    const error = validationError({ phone: ["Telefone inválido."], tenantId: ["Empresa inválida."] });

    expect(toFormErrors(error, values)).toEqual({
      form: "Empresa inválida.",
      fields: { phone: "Telefone inválido." },
    });
  });

  it("leva o erro para o campo certo quando o formulário usa outro nome que a API", () => {
    const form = { title: "", contact: null };
    const error = validationError({ contactId: ["Contato não encontrado."] });

    expect(toFormErrors(error, form, { contactId: "contact" })).toEqual({
      fields: { contact: "Contato não encontrado." },
    });
    expect(toFormErrors(error, form)).toEqual({ form: "Contato não encontrado.", fields: {} });
  });

  it("leva o erro para um campo de dentro de uma lista, e o de uma linha que não existe vira erro geral", () => {
    const form = { people: [{ name: "Ana", phones: ["11 91111-2222", "11 3333-4444"] }] };
    const error = validationError({
      "people[0].phones[1]": ["Este telefone já é de Bia."],
      "people[3].phones[0]": ["Linha que sumiu."],
    });

    expect(toFormErrors(error, form)).toEqual({
      form: "Linha que sumiu.",
      fields: { "people[0].phones[1]": "Este telefone já é de Bia." },
    });
  });

  it("aceita uma regra de nomes para um grupo de campos", () => {
    const form = { newCompany: { taxId: "" } };
    const error = validationError({ "company.taxId": ["Já existe uma empresa com este CNPJ."] });

    expect(toFormErrors(error, form, (name) => name.replace(/^company\./, "newCompany."))).toEqual({
      fields: { "newCompany.taxId": "Já existe uma empresa com este CNPJ." },
    });
  });

  it("erro sem campos vira erro geral com a mensagem da API", () => {
    const error = new ApiError(409, {
      code: "contact.duplicate",
      detail: "Já existe um contato com este e-mail.",
    });

    expect(toFormErrors(error, values)).toEqual({
      form: "Já existe um contato com este e-mail.",
      fields: {},
    });
  });

  it("erro desconhecido vira uma mensagem que a pessoa entende, sem vazar detalhe técnico", () => {
    const result = toFormErrors(new TypeError("Failed to fetch"), values);

    expect(result.fields).toEqual({});
    expect(result.form).toBe("Algo deu errado. Tente de novo em instantes.");
  });
});
