# ADR-0009: Recognizing people locally, opt-in

- Status: Proposed
- Date: 2026-12-22

## Context

The app finds faces to crop around them (ADR-0004), but does not know whose
they are. Knowing it would allow filtering and exporting by person, and later
perhaps preferring chosen people in the crop. Neither detector can tell people apart:
YuNet and `Windows.Media.FaceAnalysis` only say where a face is.

The usual method needs no training on the user's photos: a ready-made network
turns an aligned face into a vector (an *embedding*), and embeddings of the
same person are close to each other. The user names a group of similar faces,
and new faces are compared with the named ones.

Constraints: photos never leave the machine (VISION.md, REQ-NF-03), x64 and
Arm64 (ADR-0002), and a licence that allows redistribution (ADR-0004).
Embeddings identify people, so they are biometric data and more sensitive than
the face boxes stored today.

Candidates:

| Candidate | For | Against |
|---|---|---|
| **SFace** from the [OpenCV Zoo](https://github.com/opencv/opencv_zoo/tree/main/models/face_recognition_sface), on ONNX Runtime | Made to work with YuNet's landmarks; the runtime is already shipped; Apache-2.0 according to its directory; 38.7 MB, or 9.9 MB quantized | Its page does not name the training data or the benchmark behind the reported 0.994 accuracy |
| InsightFace models | Widely used | The pretrained models are, as far as we know, for non-commercial research only; not verified |
| A cloud service | No model to ship | Photos would leave the machine: excluded |
| A model trained by us | Fits our photos | Needs a large, consented data set: excluded |

### Published results for children

No measurement of SFace on children was found. Other models, as the share of
same-child pairs recognized at a false acceptance rate of 0.1 %:

| Study | Children | Model | Result |
|---|---|---|---|
| [Bahmani and Schuckers, 2022](https://arxiv.org/abs/2204.01760) | 231, aged 3–14 | MagFace | 98.3 % after 1 year, 97.2 % after 2, 94.9 % after 3 |
| same | same | FaceNet V1 | 94.8 % after 1 year, 84.3 % after 2, 76.0 % after 3 |
| [Singh et al., 2024](https://arxiv.org/abs/2408.07225) | 330, aged 3–18 | MagFace | 98.5 % after 2 years, 95.7 % after 4; 63.1 % for those enrolled at 3–5 and compared 6.5–8 years later |
| [Hossain et al., 2026](https://arxiv.org/abs/2601.01680) | 30, aged 0–3 | MagFace | within 4 months: 30.7 % for babies under 6 months, 64.7 % at 2.5–3 years |

NIST also found more [false positives in children](https://nvlpubs.nist.gov/nistpubs/ir/2019/NIST.IR.8280.pdf),
most of all in the youngest. The first two studies photographed children under
controlled conditions with the same indoor light, so family photos will likely do
worse. The results depend strongly on the model and do not stand in for measuring
SFace. No figures for siblings were found.

## Decision

Proposed, subject to the [spike](../../spikes/FaceRecognitionSpike/README.md):

- **Model**: SFace on ONNX Runtime, with the alignment and preprocessing of
  OpenCV's `FaceRecognizerSF` ported to C#, as was done for YuNet.
- **Suggest, never decide**: the app groups faces and suggests names; a person
  is assigned only when the user confirms. Uncertain faces stay unnamed.
- **Off by default**: no embedding is computed until the user turns the
  feature on, after a short explanation of what is stored.
- **Stored apart from the project**: people, confirmed faces and embeddings
  live in the user's local app data, not in the `.albumproj`. Sharing a project
  or its folder therefore never shares biometric data, and a name given in one
  project works in the next.
- **Deletable**: one person or everything can be deleted, including the
  embeddings. Turning the feature off offers to delete everything.
- **Separate pass**: recognition runs after the normal analysis and only when
  turned on, so it neither slows down nor invalidates the crop analysis.

Spike result so far: the targets are met for 8 unrelated adults and missed once an
identical twin is added; children were not measured. The status stays *Proposed*
until children are measured with SFace and the origin of the model is settled.

The status becomes *Accepted* only if the spike meets its targets. If it does
not, the record is kept with the measurements and the feature is not built.

## Consequences

- The offline principle holds: the model ships with the app, nothing is
  downloaded or uploaded.
- The package grows by 38.7 MB. The quantized model is smaller but was about 6
  times slower in the spike, over its time target.
- `YuNetFaceDetector` must also return the five landmarks, which it ignores
  today. `FaceMerger` may keep a Windows box in place of the matching YuNet
  box, so landmarks have to be matched back to the merged face. The two YuNet
  passes give clearly different landmarks for some faces, which changes the
  embedding, so the pass has to be chosen for recognition on its own.
- Faces found only by the Windows detector have no landmarks. They cannot be
  aligned this way, so the user can name them only by hand.
- People do not move with the project to another computer, and are lost with
  the local app data. An explicit export could be added later.
- For children, one set of confirmed faces is not enough over the years. The app
  should compare a face with confirmed faces of a similar capture date, and ask for
  new ones as the child grows. For babies and toddlers it should not suggest names.
- Children change quickly and relatives look alike, so mistakes are expected;
  this is why the user confirms every name. In the spike identical twins could
  not be told apart, so the user needs a way to say that two people are easily
  confused, after which the app asks instead of suggesting one of them.

## Open questions

- Do the origin of the SFace weights and their training data allow shipping
  them? To be settled before acceptance.
- Should the stored data be encrypted for the Windows user?
- Which thresholds? OpenCV's sample uses a cosine similarity of 0.363 for "same
  person", which suited the adults in the spike; children are open.
