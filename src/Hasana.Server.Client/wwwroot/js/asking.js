/** How long ids gather before they are asked for in one call. */
const GATHER_MS = 50;

/** What work gives when it does so within limit milliseconds; discard takes what it gives after that. */
export function within(limit, work, discard = () => {}) {
    return new Promise((resolve, reject) => {
        let isLate = false;
        const timer = setTimeout(() => {
            isLate = true;
            reject(new Error(`No answer came within ${limit} ms.`));
        }, limit);
        work.then(result => isLate ? discard(result) : resolve(result), reject).finally(() => clearTimeout(timer));
    });
}

/**
 * A function that answers for one id what ask, which takes a list of ids, answers for all those asked for at about the same time, by id; null for
 * an id that ask leaves out, and for all of them when it fails or takes longer than limit milliseconds.
 */
export function gather(limit, ask) {
    let gathering = null;
    return async id => {
        const { ids, answers } = gathering ??= start();
        ids.push(id);
        return (await answers)[id] ?? null;
    };

    function start() {
        const ids = [];
        const answers = new Promise(resolve => setTimeout(resolve, GATHER_MS)).then(() => {
            gathering = null;
            return within(limit, ask(ids));
        }).catch(error => {
            console.error(error);
            return {};
        });
        return { ids, answers };
    }
}
