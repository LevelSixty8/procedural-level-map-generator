# Graph Algorithms — C++

**Arizona State University coursework | John Johnson**

[Browse original source code and build instructions](https://github.com/LevelSixty8/ProjectPortfolio/tree/main/projects/cpp/graph-algorithms) · [View Graph.cpp](https://github.com/LevelSixty8/ProjectPortfolio/blob/main/projects/cpp/graph-algorithms/Graph.cpp)

## Technical overview

The program represents an undirected, unweighted graph using an adjacency matrix. It reads graph data, identifies odd-degree vertices, and computes single-source shortest paths from those vertices using Dijkstra's algorithm. The original submission includes the graph implementation, supporting data structures and a Makefile.

## Validation

The historical coursework result was 221/221 valid-graph cases. A fresh C++11 build and four-vertex path example passed on December 29, 2026, with the expected odd-degree vertices and shortest-path outputs. The full historical test suite was not rerun. The original implementation assumes valid input; malformed-input handling and unreachable-vertex presentation remain improvement areas.

The linked public source directory contains the actual original project files plus a short portfolio guide and a separately authored synthetic example.
