using Dessti.Accesos.Domain.Common;

namespace Dessti.Accesos.Domain.Hr;

/// <summary>Cuestionarios de las Guías de referencia I, II y III de la NOM-035-STPS-2018 (DOF 23/10/2018).</summary>
public enum Nom035Guide
{
    /// <summary>Acontecimientos traumáticos severos (todos los centros de trabajo).</summary>
    I = 1,

    /// <summary>Factores de riesgo psicosocial (centros de hasta 50 trabajadores).</summary>
    II = 2,

    /// <summary>Factores de riesgo psicosocial y entorno organizacional (más de 50 trabajadores).</summary>
    III = 3,
}

public enum Nom035Level
{
    Null = 0,
    Low = 1,
    Medium = 2,
    High = 3,
    VeryHigh = 4,
}

/// <param name="Section">Encabezado del bloque de preguntas.</param>
/// <param name="Condition">"Customers" o "Supervisor": solo si la persona atiende clientes o es jefe.</param>
public sealed record Nom035Item(int Number, string Text, string Section, string? Condition = null);

/// <summary>Grupo calificable (categoría o dominio) con sus ítems y los límites inferiores de Bajo, Medio, Alto y Muy alto.</summary>
public sealed record Nom035Group(string Name, int[] Items, int[] Thresholds)
{
    public Nom035Level LevelOf(int score) => Nom035.Level(score, Thresholds);
}

public sealed record Nom035GroupScore(string Name, int Score, Nom035Level Level);

/// <summary>Resultado de un cuestionario. Para la Guía I solo importa <see cref="RequiresClinical"/>.</summary>
public sealed record Nom035Result(int FinalScore, Nom035Level FinalLevel, IReadOnlyList<Nom035GroupScore> Categories, IReadOnlyList<Nom035GroupScore> Domains, bool RequiresClinical);

public static class Nom035
{
    /// <summary>Opciones de la escala (en el orden del cuestionario oficial).</summary>
    public static readonly string[] Scale = ["Siempre", "Casi siempre", "Algunas veces", "Casi nunca", "Nunca"];

    public static Nom035Level Level(int score, int[] thresholds)
    {
        var level = Nom035Level.Null;
        for (var i = 0; i < thresholds.Length; i++)
        {
            if (score >= thresholds[i])
            {
                level = (Nom035Level)(i + 1);
            }
        }

        return level;
    }

    /* ───────────── Guía de referencia I ───────────── */

    public static readonly Nom035Item[] GuideI =
    [
        new(1, "¿Ha presenciado o sufrido alguna vez, durante o con motivo del trabajo, un accidente que tenga como consecuencia la muerte, la pérdida de un miembro o una lesión grave?", "I. Acontecimiento traumático severo"),
        new(2, "¿Ha presenciado o sufrido alguna vez, durante o con motivo del trabajo, asaltos?", "I. Acontecimiento traumático severo"),
        new(3, "¿Ha presenciado o sufrido alguna vez, durante o con motivo del trabajo, actos violentos que derivaron en lesiones graves?", "I. Acontecimiento traumático severo"),
        new(4, "¿Ha presenciado o sufrido alguna vez, durante o con motivo del trabajo, un secuestro?", "I. Acontecimiento traumático severo"),
        new(5, "¿Ha presenciado o sufrido alguna vez, durante o con motivo del trabajo, amenazas?", "I. Acontecimiento traumático severo"),
        new(6, "¿Ha presenciado o sufrido alguna vez, durante o con motivo del trabajo, cualquier otro acontecimiento que ponga en riesgo su vida o salud, y/o la de otras personas?", "I. Acontecimiento traumático severo"),
        new(7, "¿Ha tenido recuerdos recurrentes sobre el acontecimiento que le provocan malestares?", "II. Recuerdos persistentes sobre el acontecimiento (durante el último mes)"),
        new(8, "¿Ha tenido sueños de carácter recurrente sobre el acontecimiento, que le producen malestar?", "II. Recuerdos persistentes sobre el acontecimiento (durante el último mes)"),
        new(9, "¿Se ha esforzado por evitar todo tipo de sentimientos, conversaciones o situaciones que le puedan recordar el acontecimiento?", "III. Esfuerzo por evitar circunstancias parecidas o asociadas al acontecimiento (durante el último mes)"),
        new(10, "¿Se ha esforzado por evitar todo tipo de actividades, lugares o personas que motivan recuerdos del acontecimiento?", "III. Esfuerzo por evitar circunstancias parecidas o asociadas al acontecimiento (durante el último mes)"),
        new(11, "¿Ha tenido dificultad para recordar alguna parte importante del evento?", "III. Esfuerzo por evitar circunstancias parecidas o asociadas al acontecimiento (durante el último mes)"),
        new(12, "¿Ha disminuido su interés en sus actividades cotidianas?", "III. Esfuerzo por evitar circunstancias parecidas o asociadas al acontecimiento (durante el último mes)"),
        new(13, "¿Se ha sentido usted alejado o distante de los demás?", "III. Esfuerzo por evitar circunstancias parecidas o asociadas al acontecimiento (durante el último mes)"),
        new(14, "¿Ha notado que tiene dificultad para expresar sus sentimientos?", "III. Esfuerzo por evitar circunstancias parecidas o asociadas al acontecimiento (durante el último mes)"),
        new(15, "¿Ha tenido la impresión de que su vida se va a acortar, que va a morir antes que otras personas o que tiene un futuro limitado?", "III. Esfuerzo por evitar circunstancias parecidas o asociadas al acontecimiento (durante el último mes)"),
        new(16, "¿Ha tenido usted dificultades para dormir?", "IV. Afectación (durante el último mes)"),
        new(17, "¿Ha estado particularmente irritable o le han dado arranques de coraje?", "IV. Afectación (durante el último mes)"),
        new(18, "¿Ha tenido dificultad para concentrarse?", "IV. Afectación (durante el último mes)"),
        new(19, "¿Ha estado nervioso o constantemente en alerta?", "IV. Afectación (durante el último mes)"),
        new(20, "¿Se ha sobresaltado fácilmente por cualquier cosa?", "IV. Afectación (durante el último mes)"),
    ];

    /// <summary>
    /// GR.I: si todo en la Sección I es "No", no requiere valoración. Si hay algún "Sí", requiere atención clínica cuando
    /// responde "Sí" en alguna pregunta de la II, en tres o más de la III, o en dos o más de la IV.
    /// </summary>
    public static bool GuideIRequiresClinical(IReadOnlyList<bool> answers)
    {
        if (answers.Count != GuideI.Length || !answers.Take(6).Any(a => a))
        {
            return false;
        }

        return answers.Skip(6).Take(2).Any(a => a)
            || answers.Skip(8).Take(7).Count(a => a) >= 3
            || answers.Skip(15).Take(5).Count(a => a) >= 2;
    }

    /* ───────────── Guía de referencia II (46 ítems) ───────────── */

    private const string IIa = "Condiciones de su centro de trabajo, cantidad y ritmo de trabajo";
    private const string IIb = "Actividades que realiza en su trabajo y responsabilidades";
    private const string IIc = "Tiempo destinado a su trabajo y responsabilidades familiares";
    private const string IId = "Decisiones que puede tomar en su trabajo";
    private const string IIe = "Capacitación e información que recibe sobre su trabajo";
    private const string IIf = "Relaciones con sus compañeros de trabajo y su jefe";
    private const string IIg = "Atención a clientes y usuarios";
    private const string IIh = "Actitudes de los trabajadores que supervisa";

    public static readonly Nom035Item[] GuideII =
    [
        new(1, "Mi trabajo me exige hacer mucho esfuerzo físico", IIa),
        new(2, "Me preocupa sufrir un accidente en mi trabajo", IIa),
        new(3, "Considero que las actividades que realizo son peligrosas", IIa),
        new(4, "Por la cantidad de trabajo que tengo debo quedarme tiempo adicional a mi turno", IIa),
        new(5, "Por la cantidad de trabajo que tengo debo trabajar sin parar", IIa),
        new(6, "Considero que es necesario mantener un ritmo de trabajo acelerado", IIa),
        new(7, "Mi trabajo exige que esté muy concentrado", IIa),
        new(8, "Mi trabajo requiere que memorice mucha información", IIa),
        new(9, "Mi trabajo exige que atienda varios asuntos al mismo tiempo", IIa),
        new(10, "En mi trabajo soy responsable de cosas de mucho valor", IIb),
        new(11, "Respondo ante mi jefe por los resultados de toda mi área de trabajo", IIb),
        new(12, "En mi trabajo me dan órdenes contradictorias", IIb),
        new(13, "Considero que en mi trabajo me piden hacer cosas innecesarias", IIb),
        new(14, "Trabajo horas extras más de tres veces a la semana", IIc),
        new(15, "Mi trabajo me exige laborar en días de descanso, festivos o fines de semana", IIc),
        new(16, "Considero que el tiempo en el trabajo es mucho y perjudica mis actividades familiares o personales", IIc),
        new(17, "Pienso en las actividades familiares o personales cuando estoy en mi trabajo", IIc),
        new(18, "Mi trabajo permite que desarrolle nuevas habilidades", IId),
        new(19, "En mi trabajo puedo aspirar a un mejor puesto", IId),
        new(20, "Durante mi jornada de trabajo puedo tomar pausas cuando las necesito", IId),
        new(21, "Puedo decidir la velocidad a la que realizo mis actividades en mi trabajo", IId),
        new(22, "Puedo cambiar el orden de las actividades que realizo en mi trabajo", IId),
        new(23, "Me informan con claridad cuáles son mis funciones", IIe),
        new(24, "Me explican claramente los resultados que debo obtener en mi trabajo", IIe),
        new(25, "Me informan con quién puedo resolver problemas o asuntos de trabajo", IIe),
        new(26, "Me permiten asistir a capacitaciones relacionadas con mi trabajo", IIe),
        new(27, "Recibo capacitación útil para hacer mi trabajo", IIe),
        new(28, "Mi jefe tiene en cuenta mis puntos de vista y opiniones", IIf),
        new(29, "Mi jefe ayuda a solucionar los problemas que se presentan en el trabajo", IIf),
        new(30, "Puedo confiar en mis compañeros de trabajo", IIf),
        new(31, "Cuando tenemos que realizar trabajo de equipo los compañeros colaboran", IIf),
        new(32, "Mis compañeros de trabajo me ayudan cuando tengo dificultades", IIf),
        new(33, "En mi trabajo puedo expresarme libremente sin interrupciones", IIf),
        new(34, "Recibo críticas constantes a mi persona y/o trabajo", IIf),
        new(35, "Recibo burlas, calumnias, difamaciones, humillaciones o ridiculizaciones", IIf),
        new(36, "Se ignora mi presencia o se me excluye de las reuniones de trabajo y en la toma de decisiones", IIf),
        new(37, "Se manipulan las situaciones de trabajo para hacerme parecer un mal trabajador", IIf),
        new(38, "Se ignoran mis éxitos laborales y se atribuyen a otros trabajadores", IIf),
        new(39, "Me bloquean o impiden las oportunidades que tengo para obtener ascenso o mejora en mi trabajo", IIf),
        new(40, "He presenciado actos de violencia en mi centro de trabajo", IIf),
        new(41, "Atiendo clientes o usuarios muy enojados", IIg, "Customers"),
        new(42, "Mi trabajo me exige atender personas muy necesitadas de ayuda o enfermas", IIg, "Customers"),
        new(43, "Para hacer mi trabajo debo demostrar sentimientos distintos a los míos", IIg, "Customers"),
        new(44, "Comunican tarde los asuntos de trabajo", IIh, "Supervisor"),
        new(45, "Dificultan el logro de los resultados del trabajo", IIh, "Supervisor"),
        new(46, "Ignoran las sugerencias para mejorar su trabajo", IIh, "Supervisor"),
    ];

    /// <summary>Tabla 2: ítems que se califican de Siempre=0 a Nunca=4 (el resto, Siempre=4 a Nunca=0).</summary>
    private static readonly HashSet<int> GuideIIAscending = [18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33];

    public static readonly Nom035Group[] GuideIICategories =
    [
        new("Ambiente de trabajo", [1, 2, 3], [3, 5, 7, 9]),
        new("Factores propios de la actividad", [4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 18, 19, 20, 21, 22, 26, 27, 41, 42, 43], [10, 20, 30, 40]),
        new("Organización del tiempo de trabajo", [14, 15, 16, 17], [4, 6, 9, 12]),
        new("Liderazgo y relaciones en el trabajo", [23, 24, 25, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 44, 45, 46], [10, 18, 28, 38]),
    ];

    public static readonly Nom035Group[] GuideIIDomains =
    [
        new("Condiciones en el ambiente de trabajo", [1, 2, 3], [3, 5, 7, 9]),
        new("Carga de trabajo", [4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 41, 42, 43], [12, 16, 20, 24]),
        new("Falta de control sobre el trabajo", [18, 19, 20, 21, 22, 26, 27], [5, 8, 11, 14]),
        new("Jornada de trabajo", [14, 15], [1, 2, 4, 6]),
        new("Interferencia en la relación trabajo-familia", [16, 17], [1, 2, 4, 6]),
        new("Liderazgo", [23, 24, 25, 28, 29], [3, 5, 8, 11]),
        new("Relaciones en el trabajo", [30, 31, 32, 44, 45, 46], [5, 8, 11, 14]),
        new("Violencia", [33, 34, 35, 36, 37, 38, 39, 40], [7, 10, 13, 16]),
    ];

    private static readonly int[] GuideIIFinal = [20, 45, 70, 90];

    /* ───────────── Guía de referencia III (72 ítems) ───────────── */

    private const string IIIa = "Condiciones ambientales de su centro de trabajo";
    private const string IIIb = "Cantidad y ritmo de trabajo";
    private const string IIIc = "Esfuerzo mental que le exige su trabajo";
    private const string IIId = "Actividades que realiza en su trabajo y responsabilidades";
    private const string IIIe = "Su jornada de trabajo";
    private const string IIIf = "Decisiones que puede tomar en su trabajo";
    private const string IIIg = "Cambios que ocurren en su trabajo";
    private const string IIIh = "Capacitación e información sobre su trabajo";
    private const string IIIi = "El o los jefes con quien tiene contacto";
    private const string IIIj = "Relaciones con sus compañeros";
    private const string IIIk = "Rendimiento, reconocimiento, pertenencia y estabilidad";
    private const string IIIl = "Actos de violencia laboral";
    private const string IIIm = "Atención a clientes y usuarios";
    private const string IIIn = "Actitudes de las personas que supervisa";

    public static readonly Nom035Item[] GuideIII =
    [
        new(1, "El espacio donde trabajo me permite realizar mis actividades de manera segura e higiénica", IIIa),
        new(2, "Mi trabajo me exige hacer mucho esfuerzo físico", IIIa),
        new(3, "Me preocupa sufrir un accidente en mi trabajo", IIIa),
        new(4, "Considero que en mi trabajo se aplican las normas de seguridad y salud en el trabajo", IIIa),
        new(5, "Considero que las actividades que realizo son peligrosas", IIIa),
        new(6, "Por la cantidad de trabajo que tengo debo quedarme tiempo adicional a mi turno", IIIb),
        new(7, "Por la cantidad de trabajo que tengo debo trabajar sin parar", IIIb),
        new(8, "Considero que es necesario mantener un ritmo de trabajo acelerado", IIIb),
        new(9, "Mi trabajo exige que esté muy concentrado", IIIc),
        new(10, "Mi trabajo requiere que memorice mucha información", IIIc),
        new(11, "En mi trabajo tengo que tomar decisiones difíciles muy rápido", IIIc),
        new(12, "Mi trabajo exige que atienda varios asuntos al mismo tiempo", IIIc),
        new(13, "En mi trabajo soy responsable de cosas de mucho valor", IIId),
        new(14, "Respondo ante mi jefe por los resultados de toda mi área de trabajo", IIId),
        new(15, "En el trabajo me dan órdenes contradictorias", IIId),
        new(16, "Considero que en mi trabajo me piden hacer cosas innecesarias", IIId),
        new(17, "Trabajo horas extras más de tres veces a la semana", IIIe),
        new(18, "Mi trabajo me exige laborar en días de descanso, festivos o fines de semana", IIIe),
        new(19, "Considero que el tiempo en el trabajo es mucho y perjudica mis actividades familiares o personales", IIIe),
        new(20, "Debo atender asuntos de trabajo cuando estoy en casa", IIIe),
        new(21, "Pienso en las actividades familiares o personales cuando estoy en mi trabajo", IIIe),
        new(22, "Pienso que mis responsabilidades familiares afectan mi trabajo", IIIe),
        new(23, "Mi trabajo permite que desarrolle nuevas habilidades", IIIf),
        new(24, "En mi trabajo puedo aspirar a un mejor puesto", IIIf),
        new(25, "Durante mi jornada de trabajo puedo tomar pausas cuando las necesito", IIIf),
        new(26, "Puedo decidir cuánto trabajo realizo durante la jornada laboral", IIIf),
        new(27, "Puedo decidir la velocidad a la que realizo mis actividades en mi trabajo", IIIf),
        new(28, "Puedo cambiar el orden de las actividades que realizo en mi trabajo", IIIf),
        new(29, "Los cambios que se presentan en mi trabajo dificultan mi labor", IIIg),
        new(30, "Cuando se presentan cambios en mi trabajo se tienen en cuenta mis ideas o aportaciones", IIIg),
        new(31, "Me informan con claridad cuáles son mis funciones", IIIh),
        new(32, "Me explican claramente los resultados que debo obtener en mi trabajo", IIIh),
        new(33, "Me explican claramente los objetivos de mi trabajo", IIIh),
        new(34, "Me informan con quién puedo resolver problemas o asuntos de trabajo", IIIh),
        new(35, "Me permiten asistir a capacitaciones relacionadas con mi trabajo", IIIh),
        new(36, "Recibo capacitación útil para hacer mi trabajo", IIIh),
        new(37, "Mi jefe ayuda a organizar mejor el trabajo", IIIi),
        new(38, "Mi jefe tiene en cuenta mis puntos de vista y opiniones", IIIi),
        new(39, "Mi jefe me comunica a tiempo la información relacionada con el trabajo", IIIi),
        new(40, "La orientación que me da mi jefe me ayuda a realizar mejor mi trabajo", IIIi),
        new(41, "Mi jefe ayuda a solucionar los problemas que se presentan en el trabajo", IIIi),
        new(42, "Puedo confiar en mis compañeros de trabajo", IIIj),
        new(43, "Entre compañeros solucionamos los problemas de trabajo de forma respetuosa", IIIj),
        new(44, "En mi trabajo me hacen sentir parte del grupo", IIIj),
        new(45, "Cuando tenemos que realizar trabajo de equipo los compañeros colaboran", IIIj),
        new(46, "Mis compañeros de trabajo me ayudan cuando tengo dificultades", IIIj),
        new(47, "Me informan sobre lo que hago bien en mi trabajo", IIIk),
        new(48, "La forma como evalúan mi trabajo en mi centro de trabajo me ayuda a mejorar mi desempeño", IIIk),
        new(49, "En mi centro de trabajo me pagan a tiempo mi salario", IIIk),
        new(50, "El pago que recibo es el que merezco por el trabajo que realizo", IIIk),
        new(51, "Si obtengo los resultados esperados en mi trabajo me recompensan o reconocen", IIIk),
        new(52, "Las personas que hacen bien el trabajo pueden crecer laboralmente", IIIk),
        new(53, "Considero que mi trabajo es estable", IIIk),
        new(54, "En mi trabajo existe continua rotación de personal", IIIk),
        new(55, "Siento orgullo de laborar en este centro de trabajo", IIIk),
        new(56, "Me siento comprometido con mi trabajo", IIIk),
        new(57, "En mi trabajo puedo expresarme libremente sin interrupciones", IIIl),
        new(58, "Recibo críticas constantes a mi persona y/o trabajo", IIIl),
        new(59, "Recibo burlas, calumnias, difamaciones, humillaciones o ridiculizaciones", IIIl),
        new(60, "Se ignora mi presencia o se me excluye de las reuniones de trabajo y en la toma de decisiones", IIIl),
        new(61, "Se manipulan las situaciones de trabajo para hacerme parecer un mal trabajador", IIIl),
        new(62, "Se ignoran mis éxitos laborales y se atribuyen a otros trabajadores", IIIl),
        new(63, "Me bloquean o impiden las oportunidades que tengo para obtener ascenso o mejora en mi trabajo", IIIl),
        new(64, "He presenciado actos de violencia en mi centro de trabajo", IIIl),
        new(65, "Atiendo clientes o usuarios muy enojados", IIIm, "Customers"),
        new(66, "Mi trabajo me exige atender personas muy necesitadas de ayuda o enfermas", IIIm, "Customers"),
        new(67, "Para hacer mi trabajo debo demostrar sentimientos distintos a los míos", IIIm, "Customers"),
        new(68, "Mi trabajo me exige atender situaciones de violencia", IIIm, "Customers"),
        new(69, "Comunican tarde los asuntos de trabajo", IIIn, "Supervisor"),
        new(70, "Dificultan el logro de los resultados del trabajo", IIIn, "Supervisor"),
        new(71, "Cooperan poco cuando se necesita", IIIn, "Supervisor"),
        new(72, "Ignoran las sugerencias para mejorar su trabajo", IIIn, "Supervisor"),
    ];

    /// <summary>Tabla 5: ítems que se califican de Siempre=0 a Nunca=4.</summary>
    private static readonly HashSet<int> GuideIIIAscending =
        [1, 4, 23, 24, 25, 26, 27, 28, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48, 49, 50, 51, 52, 53, 55, 56, 57];

    public static readonly Nom035Group[] GuideIIICategories =
    [
        new("Ambiente de trabajo", [1, 2, 3, 4, 5], [5, 9, 11, 14]),
        new("Factores propios de la actividad", [6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 23, 24, 25, 26, 27, 28, 29, 30, 35, 36, 65, 66, 67, 68], [15, 30, 45, 60]),
        new("Organización del tiempo de trabajo", [17, 18, 19, 20, 21, 22], [5, 7, 10, 13]),
        new("Liderazgo y relaciones en el trabajo", [31, 32, 33, 34, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 57, 58, 59, 60, 61, 62, 63, 64, 69, 70, 71, 72], [14, 29, 42, 58]),
        new("Entorno organizacional", [47, 48, 49, 50, 51, 52, 53, 54, 55, 56], [10, 14, 18, 23]),
    ];

    public static readonly Nom035Group[] GuideIIIDomains =
    [
        new("Condiciones en el ambiente de trabajo", [1, 2, 3, 4, 5], [5, 9, 11, 14]),
        new("Carga de trabajo", [6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 65, 66, 67, 68], [15, 21, 27, 37]),
        new("Falta de control sobre el trabajo", [23, 24, 25, 26, 27, 28, 29, 30, 35, 36], [11, 16, 21, 25]),
        new("Jornada de trabajo", [17, 18], [1, 2, 4, 6]),
        new("Interferencia en la relación trabajo-familia", [19, 20, 21, 22], [4, 6, 8, 10]),
        new("Liderazgo", [31, 32, 33, 34, 37, 38, 39, 40, 41], [9, 12, 16, 20]),
        new("Relaciones en el trabajo", [42, 43, 44, 45, 46, 69, 70, 71, 72], [10, 13, 17, 21]),
        new("Violencia", [57, 58, 59, 60, 61, 62, 63, 64], [7, 10, 13, 16]),
        new("Reconocimiento del desempeño", [47, 48, 49, 50, 51, 52], [6, 10, 14, 18]),
        new("Insuficiente sentido de pertenencia e inestabilidad", [53, 54, 55, 56], [4, 6, 8, 10]),
    ];

    private static readonly int[] GuideIIIFinal = [50, 75, 99, 140];

    public static IReadOnlyList<Nom035Item> Items(Nom035Guide guide) => guide switch
    {
        Nom035Guide.I => GuideI,
        Nom035Guide.II => GuideII,
        _ => GuideIII,
    };

    /// <summary>
    /// Califica un cuestionario II o III. <paramref name="answers"/> trae, por número de ítem, el índice de la opción
    /// (0 = Siempre … 4 = Nunca). Los ítems condicionados que no aplican (no atiende clientes / no es jefe) valen 0.
    /// </summary>
    public static Result<Nom035Result> Score(Nom035Guide guide, IReadOnlyDictionary<int, int> answers, bool servesCustomers, bool isSupervisor)
    {
        if (guide == Nom035Guide.I)
        {
            return new Error("nom035.guide_i_boolean", "La Guía I se responde con Sí o No.");
        }

        var items = Items(guide);
        var ascending = guide == Nom035Guide.II ? GuideIIAscending : GuideIIIAscending;
        var points = new Dictionary<int, int>();
        foreach (var item in items)
        {
            var applies = item.Condition switch
            {
                "Customers" => servesCustomers,
                "Supervisor" => isSupervisor,
                _ => true,
            };

            if (!applies)
            {
                points[item.Number] = 0;
                continue;
            }

            if (!answers.TryGetValue(item.Number, out var option) || option is < 0 or > 4)
            {
                return new Error("nom035.incomplete", $"Falta responder la pregunta {item.Number}.");
            }

            points[item.Number] = ascending.Contains(item.Number) ? option : 4 - option;
        }

        var categories = guide == Nom035Guide.II ? GuideIICategories : GuideIIICategories;
        var domains = guide == Nom035Guide.II ? GuideIIDomains : GuideIIIDomains;
        var final = points.Values.Sum();

        return new Nom035Result(
            final,
            Level(final, guide == Nom035Guide.II ? GuideIIFinal : GuideIIIFinal),
            categories.Select(c => new Nom035GroupScore(c.Name, c.Items.Sum(i => points[i]), c.LevelOf(c.Items.Sum(i => points[i])))).ToList(),
            domains.Select(d => new Nom035GroupScore(d.Name, d.Items.Sum(i => points[i]), d.LevelOf(d.Items.Sum(i => points[i])))).ToList(),
            false);
    }

    /// <summary>Guía recomendada según el tamaño del centro de trabajo (numeral 8.1 de la norma).</summary>
    public static Nom035Guide RecommendedGuide(int workers) => workers > 50 ? Nom035Guide.III : Nom035Guide.II;
}

public enum SurveyStatus
{
    Open = 1,
    Closed = 2,
}

/// <summary>Aplicación de un cuestionario de la NOM-035 a la empresa (campaña con fechas).</summary>
public sealed class Nom035Survey : TenantEntity
{
    private Nom035Survey() => Title = string.Empty;

    public Nom035Guide Guide { get; private set; }
    public string Title { get; private set; }
    public SurveyStatus Status { get; private set; }
    public DateOnly StartsOn { get; private set; }
    public DateOnly? EndsOn { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static Result<Nom035Survey> Create(Guid tenantId, Nom035Guide guide, string title, DateOnly startsOn, DateOnly? endsOn, DateTimeOffset nowUtc)
    {
        if (!Enum.IsDefined(guide))
        {
            return new Error("nom035.guide_invalid", "Elige la guía de referencia.");
        }

        if (endsOn is { } end && end < startsOn)
        {
            return new Error("nom035.dates_invalid", "La fecha de cierre no puede ser anterior al inicio.");
        }

        var name = string.IsNullOrWhiteSpace(title) ? $"NOM-035 Guía {guide} {startsOn:yyyy}" : title.Trim();
        return new Nom035Survey
        {
            TenantId = tenantId,
            Guide = guide,
            Title = name.Length > 150 ? name[..150] : name,
            Status = SurveyStatus.Open,
            StartsOn = startsOn,
            EndsOn = endsOn,
            CreatedAtUtc = nowUtc,
        };
    }

    public bool AcceptsAnswersOn(DateOnly today) => Status == SurveyStatus.Open && today >= StartsOn && (EndsOn is not { } end || today <= end);

    public void Close() => Status = SurveyStatus.Closed;
}

/// <summary>
/// Respuesta de un trabajador. Se guarda quién respondió solo para evitar duplicados y, en la Guía I, para canalizar a
/// atención clínica (numeral 5.5). Los resultados de las Guías II y III se presentan agregados.
/// </summary>
public sealed class Nom035Response : TenantEntity
{
    private Nom035Response() => Answers = string.Empty;

    public Guid SurveyId { get; private set; }
    public Guid EmployeeId { get; private set; }

    /// <summary>Respuestas compactas: Guía I "SNSN…" (Sí/No); Guías II y III, dígitos 0–4 por ítem ("-" si no aplica).</summary>
    public string Answers { get; private set; }

    public bool ServesCustomers { get; private set; }
    public bool IsSupervisor { get; private set; }
    public int FinalScore { get; private set; }
    public Nom035Level FinalLevel { get; private set; }
    public bool RequiresClinical { get; private set; }
    public DateTimeOffset SubmittedAtUtc { get; private set; }

    public static Result<Nom035Response> CreateGuideI(Guid tenantId, Nom035Survey survey, Guid employeeId, IReadOnlyList<bool> answers, DateTimeOffset nowUtc)
    {
        if (survey.Guide != Nom035Guide.I)
        {
            return new Error("nom035.guide_mismatch", "Este cuestionario no es la Guía I.");
        }

        // Si la Sección I es toda "No", el resto no se responde (se registra como "No").
        var normalized = answers.Count == Nom035.GuideI.Length ? answers.ToList() : null;
        if (normalized is null)
        {
            if (answers.Count == 6 && !answers.Any(a => a))
            {
                normalized = [.. answers, .. Enumerable.Repeat(false, Nom035.GuideI.Length - 6)];
            }
            else
            {
                return new Error("nom035.incomplete", "Responde todas las preguntas.");
            }
        }

        return new Nom035Response
        {
            TenantId = tenantId,
            SurveyId = survey.Id,
            EmployeeId = employeeId,
            Answers = string.Concat(normalized.Select(a => a ? 'S' : 'N')),
            RequiresClinical = Nom035.GuideIRequiresClinical(normalized),
            SubmittedAtUtc = nowUtc,
        };
    }

    public static Result<Nom035Response> CreateScored(
        Guid tenantId, Nom035Survey survey, Guid employeeId, IReadOnlyDictionary<int, int> answers, bool servesCustomers, bool isSupervisor, DateTimeOffset nowUtc)
    {
        var scored = Nom035.Score(survey.Guide, answers, servesCustomers, isSupervisor);
        if (scored.IsFailure)
        {
            return scored.Error!;
        }

        var items = Nom035.Items(survey.Guide);
        return new Nom035Response
        {
            TenantId = tenantId,
            SurveyId = survey.Id,
            EmployeeId = employeeId,
            Answers = string.Concat(items.Select(i => answers.TryGetValue(i.Number, out var v) ? (char)('0' + v) : '-')),
            ServesCustomers = servesCustomers,
            IsSupervisor = isSupervisor,
            FinalScore = scored.Value.FinalScore,
            FinalLevel = scored.Value.FinalLevel,
            SubmittedAtUtc = nowUtc,
        };
    }

    /// <summary>Respuestas como diccionario ítem → opción (para recalcular resultados agregados).</summary>
    public Dictionary<int, int> ParsedAnswers(Nom035Guide guide)
    {
        var items = Nom035.Items(guide);
        var result = new Dictionary<int, int>();
        for (var i = 0; i < items.Count && i < Answers.Length; i++)
        {
            if (Answers[i] is >= '0' and <= '4')
            {
                result[items[i].Number] = Answers[i] - '0';
            }
        }

        return result;
    }
}
